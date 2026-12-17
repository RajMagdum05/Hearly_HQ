using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Hearly.App;

// Snapshot only when a question is requested, before Hearly takes keyboard focus.
// No screenshot, title history, audio history or network request is made here.
internal sealed record QuestionContext(nint WindowHandle, int ProcessId, string ApplicationName, string WindowTitle, DateTimeOffset CapturedAt)
{
    internal ScreenWindowTarget? ScreenTarget { get; init; }

    internal static QuestionContext? Capture(QuestionContext? previous = null)
    {
        var window = GetForegroundWindow();
        if (window == 0 || GetWindowThreadProcessId(window, out var processId) == 0 ||
            processId == 0) return null;
        if (processId == Environment.ProcessId)
            return previous is null ? null : previous with { ScreenTarget = null };
        try
        {
            using var process = Process.GetProcessById((int)processId);
            if (process.ProcessName.StartsWith("Hearly.", StringComparison.OrdinalIgnoreCase)) return null;
            var title = new StringBuilder(512);
            GetWindowText(window, title, title.Capacity);
            return new(window, (int)processId, process.ProcessName, title.ToString(), DateTimeOffset.UtcNow)
            {
                ScreenTarget = ScreenWindowTarget.Read(window)
            };
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return null; }
    }

    // Source selection only needs the foreground process identity, never its title.
    internal static int? GetForegroundProcessId()
    {
        var window = GetForegroundWindow();
        return window != 0 && GetWindowThreadProcessId(window, out var pid) != 0 && pid != 0
            ? (int)pid : null;
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int maximum);
}

