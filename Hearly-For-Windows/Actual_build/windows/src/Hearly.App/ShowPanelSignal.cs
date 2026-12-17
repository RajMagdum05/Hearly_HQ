using System.Threading;

namespace Hearly.App;

// Adapted from mesomya/clicky-windows src/Clicky/Program.cs:
// named auto-reset event signals the existing instance to open its panel.
internal sealed class ShowPanelSignal : IDisposable
{
    internal const string Name = @"Local\Hearly.Windows.App.ShowPanel";
    private readonly EventWaitHandle _signal;
    private readonly RegisteredWaitHandle _wait;

    internal ShowPanelSignal(Action showPanel, string name = Name)
    {
        _signal = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        _wait = ThreadPool.RegisterWaitForSingleObject(_signal,
            (_, _) => showPanel(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    internal static bool Notify(string name = Name)
    {
        try
        {
            using var signal = EventWaitHandle.OpenExisting(name);
            return signal.Set();
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public void Dispose()
    {
        _wait.Unregister(null);
        _signal.Dispose();
    }
}
