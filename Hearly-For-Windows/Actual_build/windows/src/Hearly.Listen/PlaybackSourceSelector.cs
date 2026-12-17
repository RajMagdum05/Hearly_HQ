namespace Hearly.Listen;

/// <summary>Select one playback process and hold it across brief pauses.</summary>
public sealed class PlaybackSourceSelector
{
    private static readonly TimeSpan SilenceTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SwitchDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ForegroundHandoffDelay = TimeSpan.FromMilliseconds(750);
    private AudioSource? _current;
    private TimeSpan _lastSignal;
    private AudioSource? _candidate;
    private TimeSpan _candidateSince;
    private AudioSource? _foregroundCandidate;
    private TimeSpan _foregroundCandidateSince;

    public AudioSource? Select(IReadOnlyList<AudioSessionDiscovery.DetectedSource> sources,
        int? foregroundProcessId, TimeSpan now, bool holdVerifiedCurrent = false, bool currentHasNoVoice = false,
        bool keepTranscribedSource = false)
    {
        var playing = sources.Where(source => source.HasSignal).ToArray();
        var current = sources.FirstOrDefault(source => SameProcess(source.Source, _current));
        if (current is null && (!holdVerifiedCurrent || _current is null))
        {
            Reset();
            return Activate(Choose(playing, foregroundProcessId), now);
        }

        if (holdVerifiedCurrent)
        {
            if (current?.HasSignal == true) _lastSignal = now;
            // Foreground can redirect an unconfirmed source, but a lecture can pause between phrases.
            var foreground = !keepTranscribedSource && (current?.HasSignal != true || currentHasNoVoice)
                ? ForegroundSource(playing, foregroundProcessId, _current) : null;
            if (!SameProcess(foreground, _foregroundCandidate))
            {
                _foregroundCandidate = foreground;
                _foregroundCandidateSince = now;
            }
            if (foreground is not null && now - _foregroundCandidateSince >= ForegroundHandoffDelay)
                return Activate(foreground, now);
            return _current;
        }

        if (current?.HasSignal == true)
            return Activate(current.Source, now);

        var candidate = Choose(playing, foregroundProcessId);
        if (!SameProcess(candidate, _candidate))
        {
            _candidate = candidate;
            _candidateSince = now;
        }

        if (now - _lastSignal < SilenceTimeout)
            return _current;

        if (candidate is null)
        {
            Reset();
            return null;
        }

        // Keep the old selection until the replacement has sustained activity.
        return now - _candidateSince >= SwitchDelay ? Activate(candidate, now) : _current;
    }

    public void Reset()
    {
        _current = null;
        _candidate = null;
        _foregroundCandidate = null;
        _lastSignal = default;
        _candidateSince = default;
        _foregroundCandidateSince = default;
    }

    private AudioSource? Activate(AudioSource? source, TimeSpan now)
    {
        _current = source;
        _lastSignal = now;
        _candidate = null;
        _foregroundCandidate = null;
        return source;
    }

    private static AudioSource? Choose(AudioSessionDiscovery.DetectedSource[] playing, int? foregroundProcessId) =>
        ForegroundSource(playing, foregroundProcessId) ?? playing.FirstOrDefault()?.Source;

    private static AudioSource? ForegroundSource(AudioSessionDiscovery.DetectedSource[] playing,
        int? foregroundProcessId, AudioSource? except = null) =>
        playing.FirstOrDefault(source => !SameProcess(source.Source, except) &&
            (source.RootProcessId == foregroundProcessId || source.Source.ProcessId == foregroundProcessId))?.Source;

    private static bool SameProcess(AudioSource? first, AudioSource? second) =>
        first is null ? second is null :
        second is not null && first.ProcessId == second.ProcessId && first.StartedUtc == second.StartedUtc;
}

