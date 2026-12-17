using Hearly.Companion;

var session = new SessionController();
var changes = new List<SessionState>();
session.StateChanged += changes.Add;

void Verify(bool condition, string name)
{
    if (!condition)
        throw new InvalidOperationException($"FAIL: {name}");

    Console.WriteLine($"PASS: {name}");
}

Verify(session.State == SessionState.Idle, "Starts idle");
Verify(!session.Pause() && !session.Resume() && !session.Stop(), "Rejects invalid idle transitions");
Verify(session.Start() && session.State == SessionState.Active, "Start requires explicit activation");
Verify(!session.Start() && !session.Resume(), "Rejects duplicate start and invalid resume");
Verify(session.Pause() && session.State == SessionState.Paused, "Pauses active session");
Verify(!session.Pause() && !session.Start(), "Rejects invalid paused transitions");
Verify(session.Resume() && session.State == SessionState.Active, "Resumes paused session");
Verify(session.Stop() && session.State == SessionState.Idle, "Stops active session");
Verify(session.Start() && session.Pause() && session.Stop(), "Stop works while paused");
Verify(session.State == SessionState.Idle, "Returns to idle");
Verify(changes.SequenceEqual(new[] {
    SessionState.Active, SessionState.Paused, SessionState.Active, SessionState.Idle,
    SessionState.Active, SessionState.Paused, SessionState.Idle
}), "Only valid transitions emit state-change events");
Console.WriteLine("All session lifecycle checks passed.");
