namespace Hearly.Companion;

public enum SessionState
{
    Idle,
    Active,
    Paused
}

/// <summary>
/// Explicit opt-in session lifecycle. Capture workers will subscribe later.
/// Called on the desktop UI thread.
/// </summary>
public sealed class SessionController
{
    public SessionState State { get; private set; } = SessionState.Idle;

    public event Action<SessionState>? StateChanged;

    public bool Start() => Transition(SessionState.Idle, SessionState.Active);
    public bool Pause() => Transition(SessionState.Active, SessionState.Paused);
    public bool Resume() => Transition(SessionState.Paused, SessionState.Active);

    public bool Stop()
    {
        if (State == SessionState.Idle)
            return false;

        SetState(SessionState.Idle);
        return true;
    }

    private bool Transition(SessionState expected, SessionState next)
    {
        if (State != expected)
            return false;

        SetState(next);
        return true;
    }

    private void SetState(SessionState next)
    {
        State = next;
        StateChanged?.Invoke(next);
    }
}
