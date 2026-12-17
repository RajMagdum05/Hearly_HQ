using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class Program
{
    private const int ExStyle = -20;
    private const int Transparent = 0x20;
    private const int Layered = 0x80000;
    private const int NoActivate = 0x08000000;
    private const int Topmost = 0x8;
    private const uint NoActivatePosition = 0x10;
    private const int CaptureFrame = 0x40000000;
    private static readonly nint HwndTopmost = -1;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is 2 or 3 && args[0] == "viewer") return RunViewer(args[1], args.Length == 3 && args[2] == "--verify");
        if (args.Length is 2 or 3 or 4 && args[0] == "overlay" && long.TryParse(args[1], out long handle))
            return RunOverlay((nint)handle, args.Length >= 3 ? args[2] : null, args.Length == 4 && args[3] == "--controlled");
        if (args.Length == 3 && args[0] == "probe" && long.TryParse(args[1], out handle))
        {
            if (!IsWindow((nint)handle) || IsIconic((nint)handle)) return 2;
            SetForegroundWindow((nint)handle);
            System.Threading.Thread.Sleep(180);
            if (GetForegroundWindow() != (nint)handle || !TryGetClientBounds((nint)handle, out Bounds area)) return 3;
            SaveScreenRegion(area, args[2]);
            return 0;
        }
        Console.Error.WriteLine("Use viewer <image>, overlay <target HWND> [verification PNG], or probe <target HWND> <output PNG>.");
        return 2;
    }

    private static int RunViewer(string file, bool verify)
    {
        var bitmap = new BitmapImage(new Uri(Path.GetFullPath(file)));
        Rect desktop = SystemParameters.WorkArea;
        double width = Math.Min(1280, desktop.Width * 0.86);
        double height = Math.Min(width * bitmap.PixelHeight / bitmap.PixelWidth + 38, desktop.Height * 0.84);
        var window = new Window
        {
            Title = "Rainwater lesson · source window",
            Width = width,
            Height = height,
            Left = desktop.Left + (desktop.Width - width) / 2,
            Top = desktop.Top + (desktop.Height - height) / 2,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Topmost = verify,
            Content = new Image { Source = bitmap, Stretch = Stretch.Fill },
        };
        window.ContentRendered += (_, _) => Console.WriteLine($"ready {new WindowInteropHelper(window).Handle}");
        window.Loaded += (_, _) => _ = Task.Run(async () =>
        {
            while (await Console.In.ReadLineAsync() is string command)
            {
                if (command != "move") continue;
                await window.Dispatcher.InvokeAsync(() => { window.Left += 37; window.Top += 23; });
                Console.WriteLine("moved");
            }
            await window.Dispatcher.InvokeAsync(window.Close);
        });
        return new Application().Run(window);
    }

    private static int RunOverlay(nint target, string? capturePath, bool controlled)
    {
        if (!IsWindow(target)) { Console.Error.WriteLine("The source window handle is unavailable."); return 2; }
        string? narrationPath = Environment.GetEnvironmentVariable("HEARLY_OVERLAY_NARRATION");
        using var narration = narrationPath == null ? null : new System.Media.SoundPlayer(narrationPath);
        narration?.Load();
        bool narrationStarted = false;
        var image = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false };
        var window = new Window
        {
            Title = "Hearly teaching overlay",
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = Brushes.Transparent,
            ShowActivated = false, ShowInTaskbar = false, Topmost = true,
            WindowStartupLocation = WindowStartupLocation.Manual, Width = 1, Height = 1,
            Content = image,
        };
        nint hwnd = 0;
        Bounds? previous = null;
        bool started = false;
        int status = 0;
        nint foreground = GetForegroundWindow();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(33) };

        void FollowTarget()
        {
            if (!IsWindow(target)) { window.Close(); return; }
            bool visible = IsWindowVisible(target) && !IsIconic(target) && (controlled || GetForegroundWindow() == target);
            if (!visible)
            {
                if (window.IsVisible) { narration?.Stop(); window.Hide(); }
                return;
            }
            if (!TryGetClientBounds(target, out Bounds bounds)) return;
            if (!window.IsVisible) window.Show();
            if (bounds == previous) return;
            if (!SetWindowPos(hwnd, HwndTopmost, bounds.X, bounds.Y, bounds.Width, bounds.Height, NoActivatePosition))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            previous = bounds;
            Console.WriteLine($"bounds {bounds.X} {bounds.Y} {bounds.Width} {bounds.Height}");
        }

        window.SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(window).Handle;
            SetWindowLongPtr(hwnd, ExStyle, GetWindowLongPtr(hwnd, ExStyle) | Transparent | NoActivate);
        };
        window.Loaded += (_, _) =>
        {
            if (started) return;
            started = true;
            FollowTarget();
            long style = GetWindowLongPtr(hwnd, ExStyle);
            Console.WriteLine($"ready {hwnd} {style} {GetForegroundWindow() == foreground}");
            if ((style & (Transparent | Layered | NoActivate | Topmost)) != (Transparent | Layered | NoActivate | Topmost))
            {
                status = 1;
                window.Close();
                return;
            }
            timer.Tick += (_, _) => FollowTarget();
            timer.Start();
            _ = ReceiveFrames();
        };
        window.Closed += (_, _) => timer.Stop();

        async Task ReceiveFrames()
        {
            using Stream input = Console.OpenStandardInput();
            byte[] header = new byte[4];
            try
            {
                while (await input.ReadAsync(header.AsMemory(0, 1)).ConfigureAwait(false) != 0)
                {
                    await input.ReadExactlyAsync(header.AsMemory(1)).ConfigureAwait(false);
                    int packet = BinaryPrimitives.ReadInt32LittleEndian(header);
                    bool verify = (packet & CaptureFrame) != 0;
                    int length = packet & ~CaptureFrame;
                    if (length is <= 0 or > 8 * 1024 * 1024) throw new InvalidDataException("Invalid overlay frame length.");
                    byte[] png = new byte[length];
                    await input.ReadExactlyAsync(png).ConfigureAwait(false);
                    await window.Dispatcher.InvokeAsync(() =>
                    {
                        using var memory = new MemoryStream(png);
                        image.Source = BitmapFrame.Create(memory, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        if (!narrationStarted && narration != null && window.IsVisible)
                        {
                            narrationStarted = true;
                            narration.Play();
                            Console.WriteLine("narrating");
                        }
                    }, DispatcherPriority.Render);
                    if (verify && capturePath != null && previous is Bounds area)
                    {
                        await Task.Delay(150).ConfigureAwait(false);
                        await window.Dispatcher.InvokeAsync(() =>
                        {
                            if (!controlled && GetForegroundWindow() != target)
                                throw new InvalidOperationException("The lesson window lost focus before capture.");
                            SaveScreenRegion(area, capturePath);
                        });
                        Console.WriteLine("captured");
                    }
                }
            }
            catch (Exception ex)
            {
                status = 1;
                Console.Error.WriteLine(ex.Message);
            }
            finally
            {
                if (!window.Dispatcher.HasShutdownStarted) await window.Dispatcher.InvokeAsync(window.Close);
            }
        }

        new Application().Run(window);
        return status;
    }

    private static void SaveScreenRegion(Bounds area, string path)
    {
        using var bitmap = new System.Drawing.Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var screen = System.Drawing.Graphics.FromHwnd(0);
        using var image = System.Drawing.Graphics.FromImage(bitmap);
        nint source = screen.GetHdc();
        try
        {
            nint destination = image.GetHdc();
            try
            {
                const uint sourceCopyWithLayeredWindows = 0x40CC0020;
                if (!BitBlt(destination, 0, 0, area.Width, area.Height, source, area.X, area.Y, sourceCopyWithLayeredWindows))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { image.ReleaseHdc(destination); }
        }
        finally { screen.ReleaseHdc(source); }
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    private static bool TryGetClientBounds(nint hwnd, out Bounds bounds)
    {
        bounds = default;
        var origin = new Point();
        if (!GetClientRect(hwnd, out ClientRect rect) || !ClientToScreen(hwnd, ref origin) || rect.Right <= 0 || rect.Bottom <= 0) return false;
        bounds = new Bounds(origin.X, origin.Y, rect.Right, rect.Bottom);
        return true;
    }

    private readonly record struct Bounds(int X, int Y, int Width, int Height);
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct ClientRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out ClientRect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref Point point);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
}
