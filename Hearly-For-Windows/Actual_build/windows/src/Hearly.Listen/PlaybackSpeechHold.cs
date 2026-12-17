namespace Hearly.Listen;

/// <summary>Keeps a capture session through short pauses between speech spans.</summary>
public sealed class PlaybackSpeechHold(TimeSpan startedAt)
{
    public static TimeSpan Duration { get; } = TimeSpan.FromSeconds(30);
    private TimeSpan _lastSpeech = startedAt;
    private long _observedStarts, _observedPackets;

    public TimeSpan Remaining(TimeSpan now, SpeechActivitySnapshot? speech)
    {
        if (speech is { } sample)
        {
            if (sample.StartedSpans > _observedStarts ||
                sample.InSpeech && sample.AnalyzedPackets > _observedPackets)
                _lastSpeech = now;
            _observedPackets = sample.AnalyzedPackets;
            _observedStarts = sample.StartedSpans;
        }
        return TimeSpan.FromTicks(Math.Max(0, (Duration - (now - _lastSpeech)).Ticks));
    }
}

