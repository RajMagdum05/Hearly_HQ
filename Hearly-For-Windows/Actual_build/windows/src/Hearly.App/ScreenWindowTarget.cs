using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Hearly.Listen;

namespace Hearly.App;

internal enum ScreenWindowStatus { Ready, WindowUnavailable, WindowAmbiguous }

internal sealed record ScreenWindowResolution(ScreenWindowStatus Status, ScreenWindowTarget? Target,
    bool UsesTabEvidence = false);

internal sealed record ScreenWindowTarget(nint Handle, AudioSource Owner, uint ThreadId, string ClassName, CaptureApp App)
{
    private const uint RootWindow = 2, OwnerWindow = 4;
    private const int DwmCloaked = 14;
    private static readonly HashSet<string> ScreenExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Hearly", "1Password", "Bitwarden", "KeePass", "KeePassXC", "CredentialUIBroker",
        "SecHealthUI", "SecurityHealthSystray", "LockApp", "LogonUI", "ApplicationFrameHost"
    };

    internal static ScreenWindowTarget? ReadForeground() => Read(GetForegroundWindow());

    internal bool IsValid() => TryRead(Handle) is { } current && current == this && IsUsable(Handle);

    internal bool BelongsTo(AudioSource source) => SameProcessTree(source, Owner);

    internal string? ReadBrowserCaption()
    {
        if (ClassName != "Chrome_WidgetWin_1" && ClassName != "MozillaWindowClass") return null;
        var title = new StringBuilder(1024);
        return GetWindowText(Handle, title, title.Capacity) > 0 ? title.ToString() : "";
    }

    internal static ScreenWindowTarget? Read(nint window) =>
        TryRead(window) is { } target && IsUsable(window) ? target : null;

    internal static ScreenWindowResolution ResolveAutomatic(
        AudioSource playingSource, CaptureApp approvedApp, bool verifyKnownBrowserTab = false)
    {
        if (!HasInteractiveDesktop() || CaptureAppInventory.Resolve(playingSource) is not { } currentApp ||
            !string.Equals(currentApp.Id, approvedApp.Id, StringComparison.OrdinalIgnoreCase))
            return new(ScreenWindowStatus.WindowUnavailable, null);

        var candidates = new List<ScreenWindowTarget>();
        if (!EnumWindows((window, _) =>
        {
            // Count minimized and protected windows as possible sources as well.
            // Their presence must not redirect capture to a different window.
            if (IsWindowVisible(window) && GetWindow(window, OwnerWindow) == 0 &&
                TryRead(window) is { } target &&
                string.Equals(target.App.Id, approvedApp.Id, StringComparison.OrdinalIgnoreCase))
                candidates.Add(target);
            return true;
        }, 0))
            return new(ScreenWindowStatus.WindowUnavailable, null);
        candidates.RemoveAll(target => !SameProcessTree(playingSource, target.Owner));
        if (candidates.Count == 0) return new(ScreenWindowStatus.WindowUnavailable, null);

        bool usesTabEvidence = candidates.Count > 1;
        var selected = usesTabEvidence ? BrowserScreenTabs.FindPlayingWindow(candidates, out _) : candidates[0];
        if (!usesTabEvidence && verifyKnownBrowserTab && selected?.ClassName == "Chrome_WidgetWin_1")
        {
            var playing = BrowserScreenTabs.FindPlayingWindow(candidates, out var sawPlayback);
            if (sawPlayback)
            {
                selected = playing;
                usesTabEvidence = true;
            }
        }
        if (selected is null) return new(ScreenWindowStatus.WindowAmbiguous, null);
        if (!selected.IsValid()) return new(ScreenWindowStatus.WindowUnavailable, null);
        return new(ScreenWindowStatus.Ready, selected, usesTabEvidence);
    }

    private static bool SameProcessTree(AudioSource source, AudioSource owner)
    {
        if (source.ProcessId == owner.ProcessId) return source.StartedUtc == owner.StartedUtc;
        var pair = new AudioSessionDiscovery.DetectedSource[] { new(source, true, 0), new(owner, true, 0) };
        return AudioSessionDiscovery.SharePlaybackProcessRoot(pair[0], pair[1]);
    }

    private static ScreenWindowTarget? TryRead(nint window)
    {
        if (window == 0 || GetAncestor(window, RootWindow) != window) return null;
        var thread = GetWindowThreadProcessId(window, out var pid);
        if (thread == 0 || pid == 0 || pid == Environment.ProcessId) return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (process.ProcessName.StartsWith("Hearly.", StringComparison.OrdinalIgnoreCase) ||
                ScreenExcludedProcesses.Contains(process.ProcessName)) return null;
            var owner = AudioSource.FromProcess(process);
            if (CaptureAppInventory.Resolve(owner) is not { } app) return null;
            var name = new StringBuilder(256);
            if (GetClassName(window, name, name.Capacity) == 0 ||
                GetWindowThreadProcessId(window, out var verifiedPid) != thread || verifiedPid != pid)
                return null;
            return new(window, owner, thread, name.ToString(), app);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    private static bool IsUsable(nint window) =>
        HasInteractiveDesktop() && IsWindowVisible(window) && !IsIconic(window) &&
        GetClientRect(window, out var rect) && rect.Right > rect.Left && rect.Bottom > rect.Top &&
        DwmGetWindowAttribute(window, DwmCloaked, out var cloaked, sizeof(int)) == 0 && cloaked == 0 &&
        (!GetWindowDisplayAffinity(window, out var affinity) || affinity == 0);

    private static bool HasInteractiveDesktop()
    {
        const uint readObjects = 1;
        var input = OpenInputDesktop(0, false, readObjects);
        if (input == 0) return false;
        try
        {
            var currentName = ReadDesktopName(GetThreadDesktop(GetCurrentThreadId()));
            return currentName is not null &&
                string.Equals(currentName, ReadDesktopName(input), StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseDesktop(input); }
    }

    private static string? ReadDesktopName(nint desktop)
    {
        const int nameIndex = 2;
        var name = new StringBuilder(256);
        return desktop != 0 && GetUserObjectInformation(desktop, nameIndex, name, name.Capacity * sizeof(char), out _)
            ? name.ToString() : null;
    }

    internal string ToStartupArgument() => FormattableString.Invariant(
        $"--screen-target={Handle.ToInt64()},{Owner.ProcessId},{Owner.StartedUtc.Ticks},{ThreadId}");

    internal static ScreenWindowTarget? FromStartupArguments(IEnumerable<string> arguments)
    {
        const string prefix = "--screen-target=";
        var value = arguments.FirstOrDefault(argument => argument.StartsWith(prefix, StringComparison.Ordinal));
        if (value is null || value[prefix.Length..].Split(',') is not [var handle, var pid, var ticks, var thread] ||
            !long.TryParse(handle, CultureInfo.InvariantCulture, out var hwnd) ||
            !int.TryParse(pid, CultureInfo.InvariantCulture, out var processId) ||
            !long.TryParse(ticks, CultureInfo.InvariantCulture, out var started) ||
            !uint.TryParse(thread, CultureInfo.InvariantCulture, out var threadId)) return null;
        var target = Read((nint)hwnd);
        return target is not null && target.Owner.ProcessId == processId &&
            target.Owner.StartedUtc.Ticks == started && target.ThreadId == threadId ? target : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { internal int Left, Top, Right, Bottom; }
    private delegate bool EnumWindowsCallback(nint window, nint state);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern nint GetThreadDesktop(uint threadId);
    [DllImport("user32.dll")] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetUserObjectInformation(nint handle, int index, StringBuilder name, int bytes, out int needed);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, nint state);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint direction);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int capacity);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}
