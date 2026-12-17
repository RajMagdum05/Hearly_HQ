namespace Hearly.App;

internal enum ScreenCaptureReason { SourceStart, Periodic, ScrollSettled, TypingPaused }

internal sealed class ScreenCandidateSchedule
{
    private const int PeriodMs = 1000, MinimumSpacingMs = 300;
    private long? _lastCheck;
    private long _inputDue;
    private ScreenCaptureReason? _inputReason;

    internal void NotifyInput(ScreenCaptureReason reason, long now)
    {
        _inputReason = reason;
        _inputDue = now + (reason == ScreenCaptureReason.TypingPaused ? 400 : 250);
    }

    internal ScreenCaptureReason? TryTake(long now)
    {
        if (_lastCheck is long last && now - last < MinimumSpacingMs) return null;
        ScreenCaptureReason? reason;
        if (_lastCheck is null) reason = ScreenCaptureReason.SourceStart;
        else if (_inputReason is not null && now >= _inputDue)
        {
            reason = _inputReason;
            _inputReason = null;
        }
        else if (now - _lastCheck >= PeriodMs) reason = ScreenCaptureReason.Periodic;
        else return null;
        _lastCheck = now;
        return reason;
    }

    internal void Reset()
    {
        _lastCheck = null;
        _inputReason = null;
    }
}
