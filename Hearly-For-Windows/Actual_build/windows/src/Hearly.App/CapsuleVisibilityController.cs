using System.Windows.Threading;

namespace Hearly.App;

/// <summary>
/// Owns when the floating capsule is on screen. Hidden until the first wake word. While the user is
/// interacting (listening, transcribing, answering, panel open) it always stays visible. When idle it stays
/// visible for <see cref="IdleVisible"/>, then hides for a random 5-7 minutes and comes back; saying "Hearly"
/// during that rest brings it back at once and restarts the idle countdown.
/// </summary>
internal sealed class CapsuleVisibilityController
{
    internal static readonly TimeSpan IdleVisible = TimeSpan.FromMinutes(3);
    internal static readonly TimeSpan HiddenMinimum = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan HiddenMaximum = TimeSpan.FromMinutes(7);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(250);

    private enum Mode { Dormant, Visible, Resting, AlwaysVisible }

    private readonly MainWindow _capsule;
    private readonly Func<bool> _isInteracting;
    private readonly DispatcherTimer _timer;
    private Mode _mode = Mode.Dormant;
    private long _deadline;

    internal CapsuleVisibilityController(MainWindow capsule, Func<bool> isInteracting)
    {
        _capsule = capsule;
        _isInteracting = isInteracting;
        _timer = new DispatcherTimer { Interval = CheckInterval };
        _timer.Tick += (_, _) => Refresh();
    }

    /// <summary>Starts watching for interaction; the capsule stays hidden until a wake word or interaction.</summary>
    internal void Start() => _timer.Start();

    internal void Stop() => _timer.Stop();

    /// <summary>"Hearly" was heard, or the user asked to open Hearly: show now and restart the idle countdown.</summary>
    internal void Wake()
    {
        _tentative = null;
        if (_mode != Mode.AlwaysVisible) ShowFor(IdleVisible);
        else Show();
    }

    /// <summary>
    /// A likely "Hearly" is still being confirmed: show the capsule now so it appears without waiting. If it is
    /// not confirmed, <see cref="Retract"/> hides it again and restores the earlier hidden state.
    /// Does nothing when the capsule is already on screen.
    /// </summary>
    internal void ShowTentatively()
    {
        if (_mode == Mode.AlwaysVisible || _capsule.IsShownOrShowing) return;
        _tentative = (_mode, _deadline);
        ShowFor(IdleVisible);
    }

    /// <summary>The likely "Hearly" was not confirmed: hide again unless the user started interacting.</summary>
    internal void Retract()
    {
        if (_tentative is not { } before) return;
        _tentative = null;
        if (_isInteracting() || _mode != Mode.Visible) return;
        (_mode, _deadline) = before;
        _capsule.DisappearAnimated(silent: true);
    }

    private (Mode Mode, long Deadline)? _tentative;

    /// <summary>Wake word detection is unavailable, so the capsule never hides (previous behaviour).</summary>
    internal void KeepVisible()
    {
        _mode = Mode.AlwaysVisible;
        Show();
    }

    /// <summary>Re-evaluates immediately; called by the timer and after user actions.</summary>
    internal void Refresh()
    {
        if (_mode == Mode.AlwaysVisible) return;
        if (_isInteracting())
        {
            ShowFor(IdleVisible);
            return;
        }
        if (Environment.TickCount64 < _deadline) return;
        if (_mode == Mode.Visible)
        {
            _mode = Mode.Resting;
            _deadline = Environment.TickCount64 + (long)(HiddenMinimum.TotalMilliseconds +
                Random.Shared.NextDouble() * (HiddenMaximum - HiddenMinimum).TotalMilliseconds);
            _capsule.DisappearAnimated();
        }
        else if (_mode == Mode.Resting) ShowFor(IdleVisible);
    }

    private void ShowFor(TimeSpan duration)
    {
        _mode = Mode.Visible;
        _deadline = Environment.TickCount64 + (long)duration.TotalMilliseconds;
        Show();
    }

    private void Show()
    {
        if (_capsule.IsShownOrShowing) return;
        _capsule.AppearAnimated();
    }
}
