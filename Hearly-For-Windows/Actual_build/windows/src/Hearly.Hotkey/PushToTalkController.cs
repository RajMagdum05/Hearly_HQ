namespace Hearly.Hotkey;

public sealed class PushToTalkController
{
    public bool IsHeld { get; private set; }
    public event Action<bool>? HeldChanged;

    public bool Press(bool chordStillDown)
    {
        if (!chordStillDown || IsHeld) return false;
        IsHeld = true;
        HeldChanged?.Invoke(true);
        return true;
    }

    public bool UpdateChord(bool chordStillDown)
    {
        if (!IsHeld || chordStillDown) return false;
        IsHeld = false;
        HeldChanged?.Invoke(false);
        return true;
    }

    public void Cancel() => UpdateChord(false);
}
