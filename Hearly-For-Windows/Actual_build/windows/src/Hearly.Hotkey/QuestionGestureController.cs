namespace Hearly.Hotkey;

/// <summary>Pure gesture state machine. The host supplies hold and double-tap deadlines.</summary>
public sealed class QuestionGestureController
{
    public enum Action { None, WaitForTap, OpenText, StartHold, FinishVoice, StartContinuous }
    private bool _down, _pendingTap, _secondPress, _holding, _continuous, _ignoreRelease;
    public const int HoldMilliseconds = 200;
    public const int DoubleTapMilliseconds = 300;
    public bool IsContinuous => _continuous;
    public Action Press()
    {
        if (_down) return Action.None;
        _down = true;
        if (_continuous)
        {
            _continuous = false;
            _ignoreRelease = true;
            return Action.FinishVoice;
        }
        _secondPress = _pendingTap;
        _pendingTap = false;
        return Action.None;
    }
    public Action HoldElapsed()
    {
        if (!_down || _ignoreRelease || _holding || _continuous) return Action.None;
        _holding = true;
        _secondPress = false;
        return Action.StartHold;
    }
    public Action Release()
    {
        if (!_down) return Action.None;
        _down = false;
        if (_ignoreRelease) { _ignoreRelease = false; return Action.None; }
        if (_holding) { _holding = false; return Action.FinishVoice; }
        if (_secondPress)
        {
            _secondPress = false;
            _continuous = true;
            return Action.StartContinuous;
        }
        _pendingTap = true;
        return Action.WaitForTap;
    }
    /// <summary>Enters hands-free listening without a key press (the "Hearly listen" wake phrase).</summary>
    public Action StartContinuous()
    {
        if (_down || _continuous) return Action.None;
        _pendingTap = _secondPress = _holding = false;
        _continuous = true;
        return Action.StartContinuous;
    }
    public Action TapElapsed()
    {
        if (!_pendingTap) return Action.None;
        _pendingTap = false;
        return Action.OpenText;
    }
    public void Reset()
    {
        _pendingTap = _secondPress = _holding = _continuous = false;
        _ignoreRelease = _down;
    }
}
