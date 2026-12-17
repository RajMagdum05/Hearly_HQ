namespace Hearly.App;

/// <summary>Local placeholder only: no inference, no persistence, no audio retention.</summary>
internal sealed class DemoQuestionFlow
{
    internal enum Phase { Idle, Processing, Responding, FollowUp }
    internal Phase State { get; private set; }
    internal string? LastReply { get; private set; }
    internal string? CurrentReply { get; private set; }
    internal sealed record Turn(string Question, string Reply);
    internal System.Collections.ObjectModel.ObservableCollection<Turn> History { get; } = new();
    private string pending = "";
    internal void Begin(string question)
    {
        CurrentReply = null;
        pending = question;
        State = Phase.Processing;
    }
    internal Phase Advance()
    {
        if (State == Phase.Processing)
        {
            Complete(pending, "Demo response: question received. AI answers are not connected yet.");
        }
        else if (State == Phase.Responding) State = Phase.FollowUp;
        return State;
    }
    internal void Complete(string question, string answer)
    {
        CurrentReply = answer;
        LastReply = answer;
        History.Add(new Turn(question, answer));
        pending = "";
        if (History.Count > 20) History.RemoveAt(0);
        State = Phase.Responding;
    }

    internal void RecordReply(string question, string reply)
    {
        CurrentReply = reply;
        LastReply = reply;
        History.Add(new Turn(question, reply));
        if (History.Count > 20) History.RemoveAt(0);
        State = Phase.FollowUp;
    }

    internal void Cancel()
    {
        CurrentReply = null;
        pending = "";
        State = Phase.Idle;
    }
}
