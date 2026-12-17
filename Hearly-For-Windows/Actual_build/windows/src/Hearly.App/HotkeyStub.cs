using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Hearly.App;

/// <summary>
/// After "Quit Hearly", a tiny copy of Hearly stays behind holding only Alt+X: no window, tray icon,
/// microphone, audio capture or speech models. Pressing Alt+X starts the full Hearly with the ask box open,
/// and the stub exits. "Quit completely" ends Hearly without leaving it. When the full Hearly starts by any
/// other route it tells the stub to exit first, so the two never hold Alt+X at the same time.
/// </summary>
internal static class HotkeyStub
{
    internal const string Argument = "--hotkey-stub", AskArgument = "--ask";
    private const string MutexName = @"Local\Hearly.Windows.HotkeyStub", ExitName = @"Local\Hearly.Windows.HotkeyStub.Exit";
    private const string AppMutexName = @"Local\Hearly.Windows.App.Instance";
    private const int HotkeyId = 0x4843, WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001, ModNoRepeat = 0x4000, VkX = 0x58;

    /// <summary>Starts the stub as a separate process (used when the user quits Hearly).</summary>
    internal static void Launch()
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Argument) { UseShellExecute = false }); }
        catch (Exception) { }
    }

    /// <summary>Called by the full Hearly on start: ends a waiting stub and waits until it has let go of Alt+X.</summary>
    internal static void Dismiss()
    {
        if (!Mutex.TryOpenExisting(MutexName, out var stub)) return;
        using (stub)
        {
            ShowPanelSignal.Notify(ExitName);
            try { if (stub.WaitOne(2000)) stub.ReleaseMutex(); }
            catch (AbandonedMutexException) { stub.ReleaseMutex(); }
        }
    }

    /// <summary>Runs this process as the stub. Returns when the process should shut down.</summary>
    internal static void Run(System.Windows.Application app)
    {
        var mutex = new Mutex(true, MutexName, out var owns);
        var appRunning = false;
        if (owns && Mutex.TryOpenExisting(AppMutexName, out var appMutex))
        {
            // Started by a quitting Hearly: wait for it to finish exiting. Still held after that means it is running.
            using (appMutex)
            {
                bool free;
                try { free = appMutex.WaitOne(5000); } catch (AbandonedMutexException) { free = true; }
                if (free) appMutex.ReleaseMutex(); else appRunning = true;
            }
        }
        if (!owns || appRunning)
        {
            // Another stub already waits, or the full Hearly is running and holds Alt+X itself.
            if (owns) mutex.ReleaseMutex();
            mutex.Dispose();
            app.Shutdown();
            return;
        }

        // Message-only window: receives WM_HOTKEY, never shown, not in Alt+Tab.
        var source = new HwndSource(new HwndSourceParameters("Hearly hotkey") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        var registered = false;
        var retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        ShowPanelSignal? exitSignal = null;

        var stopped = false;
        void Stop(bool startHearly)
        {
            if (stopped) return;
            stopped = true;
            var target = startHearly ? ScreenWindowTarget.ReadForeground() : null;
            retry.Stop();
            if (registered) UnregisterHotKey(source.Handle, HotkeyId);
            registered = false;
            exitSignal?.Dispose();
            source.Dispose();
            mutex.ReleaseMutex();
            mutex.Dispose();
            if (startHearly)
            {
                try
                {
                    var launch = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
                    launch.ArgumentList.Add(AskArgument);
                    if (target is not null) launch.ArgumentList.Add(target.ToStartupArgument());
                    Process.Start(launch);
                }
                catch (Exception) { }
            }
            app.Shutdown();
        }

        void Register()
        {
            registered = RegisterHotKey(source.Handle, HotkeyId, ModAlt | ModNoRepeat, VkX);
            if (registered) retry.Stop(); else retry.Start();
        }

        source.AddHook((nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) =>
        {
            if (msg == WmHotkey && wParam == HotkeyId && registered)
            {
                handled = true;
                Stop(startHearly: true);
            }
            return 0;
        });
        exitSignal = new ShowPanelSignal(() => app.Dispatcher.BeginInvoke(() => Stop(startHearly: false)), ExitName);
        retry.Tick += (_, _) => Register();
        Register();

        // Give back the start-up memory; the stub only waits for one message.
        var trim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        trim.Tick += (_, _) =>
        {
            trim.Stop();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1);
        };
        trim.Start();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(nint process, nint minimum, nint maximum);
}
