using System.Buffers;

namespace Hearly.Listen.Vad;

public enum SpeechEventKind
{
    /// <summary>Speech confirmed. <see cref="SpeechEvent.SpanStartTs"/> is the (pre-rolled) start of the span.</summary>
    Started,
    /// <summary>Speech is still going. Emitted every <see cref="SpeechDetectorOptions.OngoingIntervalMs"/>.</summary>
    Ongoing,
    /// <summary>Speech span closed. <see cref="SpeechEvent.TsMs"/> is the (post-padded) end of the span.</summary>
    Ended,
}

/// <param name="Kind">Started, Ongoing or Ended.</param>
/// <param name="TsMs">Stream timestamp this event describes: span start, current time, or span end.</param>
/// <param name="DetectedAtTsMs">Stream timestamp of the audio already consumed when the event fired (decision latency = this minus the real boundary).</param>
/// <param name="SpanStartTs">Start of the span this event belongs to.</param>
/// <param name="Probability">Latest raw Silero probability for the window that triggered the event.</param>
/// <param name="SpeechMs">Ended only: span length including padding.</param>
/// <param name="MeanProbability">Ended only: mean probability across the span's windows.</param>
/// <param name="ForcedSplit">Ended only: span was cut because it reached MaxSpeechMs, not because speech stopped. A Started event with the same boundary follows immediately.</param>
/// <param name="Interrupted">Ended only: closed by Flush/MarkDiscontinuity (pause, source exit, device change), not by silence.</param>
public readonly record struct SpeechEvent(
    SpeechEventKind Kind, long TsMs, long DetectedAtTsMs, long SpanStartTs, float Probability,
    long SpeechMs = 0, float MeanProbability = 0, bool ForcedSplit = false, bool Interrupted = false);

public sealed class SpeechDetectorOptions
{
    /// <summary>Probability at or above which a window counts as speech.</summary>
    public float Threshold { get; set; } = 0.5f;
    /// <summary>Probability below which a window counts as silence (hysteresis). Null = Threshold - 0.15.</summary>
    public float? NegativeThreshold { get; set; }
    /// <summary>Speech must persist this long before Started fires. Rejects clicks and short noises.</summary>
    public int MinSpeechMs { get; set; } = 200;
    /// <summary>Silence must persist this long before Ended fires. Pauses shorter than this are joined.</summary>
    public int MinSilenceMs { get; set; } = 400;
    /// <summary>Audio kept before the first speech window (reported in span start; never overlaps the previous span).</summary>
    public int PreRollMs { get; set; } = 300;
    /// <summary>Audio kept after the last speech window. Must be &lt;= MinSilenceMs.</summary>
    public int PostPadMs { get; set; } = 200;
    /// <summary>Longest span before a forced split (at the lowest-probability point in the last <see cref="SplitSearchMs"/>).</summary>
    public int MaxSpeechMs { get; set; } = 30_000;
    public int SplitSearchMs { get; set; } = 3_000;
    public int OngoingIntervalMs { get; set; } = 500;
    /// <summary>A chunk whose timestamp differs from the expected one by more than this is treated as a discontinuity.</summary>
    public int GapToleranceMs { get; set; } = 100;

    public float NegativeOrDefault => NegativeThreshold ?? Math.Max(0.01f, Threshold - 0.15f);
}

/// <summary>
/// The connection point for incoming PCM. Contract:
/// <list type="bullet">
/// <item>Input: 16 kHz, mono, signed 16-bit (or float -1..1) samples, any chunk size.</item>
/// <item>Each chunk carries the stream timestamp (ms, the shared capture clock) of its first sample.</item>
/// <item>A chunk that does not continue the previous one (gap or backward jump) closes any open span (Interrupted) and restarts the model.</item>
/// <item>Events are raised synchronously on the calling thread inside <see cref="Push(ReadOnlySpan{short}, long)"/>.</item>
/// <item>One instance per audio source; not thread-safe; call <see cref="Flush"/> on pause/source exit.</item>
/// </list>
/// </summary>
public interface ISpeechDetector : IDisposable
{
    event Action<SpeechEvent>? SpeechChanged;
    void Push(ReadOnlySpan<short> pcm16Mono16k, long chunkStartTsMs);
    void Push(ReadOnlySpan<float> pcmFloatMono16k, long chunkStartTsMs);
    /// <summary>Marks a break in continuity (loopback discontinuity flag, device change). Closes any open span as Interrupted.</summary>
    void MarkDiscontinuity();
    /// <summary>Closes any open span as Interrupted (pause, source exit, shutdown). Detector can be reused.</summary>
    void Flush();
}

public sealed class SpeechDetector : ISpeechDetector
{
    private const int Win = SileroVadModel.WindowSamples;
    private readonly SileroVadModel _model;
    private readonly bool _ownsModel;
    private readonly SpeechDetectorOptions _o;
    private readonly float _on, _off;
    private readonly float[] _win = new float[Win];
    private int _fill;
    private bool _haveAnchor;
    private long _anchorTs;          // timestamp of sample 0 of this continuous run
    private long _sample;            // samples consumed in this run (including partial window)
    private long _prevEndTs = long.MinValue;  // end of previous span, for non-overlap
    private long _lastSeenTs;        // end of audio consumed

    // state machine
    private bool _inSpeech;
    private long _pendingStart = -1; private int _pendingBelow;
    private long _spanStartTs, _lastSpeechEndTs, _silenceStartTs = -1, _lastOngoingTs;
    private double _probSum; private int _probCount;
    private readonly List<(long ts, float p)> _recent = new();   // window (start ts, p) since span start, for split search

    public event Action<SpeechEvent>? SpeechChanged;
    /// <summary>Raw probability of the most recent window (diagnostics / threshold tuning).</summary>
    public float LastProbability { get; private set; }
    /// <summary>Optional per-window hook: (window start ts ms, probability). For tuning and tests.</summary>
    public Action<long, float>? WindowObserver { get; set; }
    public long WindowsProcessed { get; private set; }
    public bool InSpeech => _inSpeech;

    public SpeechDetector(SpeechDetectorOptions? options = null, SileroVadModel? model = null)
    {
        _o = options ?? new SpeechDetectorOptions();
        if (_o.PostPadMs > _o.MinSilenceMs) throw new ArgumentException("PostPadMs must be <= MinSilenceMs.");
        _on = _o.Threshold; _off = _o.NegativeOrDefault;
        _model = model ?? new SileroVadModel();
        _ownsModel = model is null;
    }

    private long TsOf(long sample) => _anchorTs + sample * 1000 / SileroVadModel.SampleRate;

    public void Push(ReadOnlySpan<short> pcm, long chunkStartTsMs)
    {
        BeginChunk(chunkStartTsMs);
        float[]? rented = null;
        try
        {
            // Convert in bounded slices so large pushes do not allocate.
            rented = ArrayPool<float>.Shared.Rent(4096);
            for (int off = 0; off < pcm.Length; off += 4096)
            {
                int n = Math.Min(4096, pcm.Length - off);
                for (int i = 0; i < n; i++) rented[i] = pcm[off + i] / 32768f;
                Feed(rented.AsSpan(0, n));
            }
        }
        finally { if (rented != null) ArrayPool<float>.Shared.Return(rented); }
    }

    public void Push(ReadOnlySpan<float> pcm, long chunkStartTsMs)
    {
        BeginChunk(chunkStartTsMs);
        Feed(pcm);
    }

    private void BeginChunk(long chunkStartTsMs)
    {
        if (!_haveAnchor) { StartRun(chunkStartTsMs); return; }
        long expected = TsOf(_sample);
        if (Math.Abs(chunkStartTsMs - expected) > _o.GapToleranceMs)
        {
            CloseOpenSpan(interrupted: true);
            StartRun(chunkStartTsMs);
        }
    }

    private void StartRun(long ts)
    {
        _haveAnchor = true; _anchorTs = ts; _sample = 0; _fill = 0; _lastSeenTs = ts;
        _model.Reset();
        _inSpeech = false; _pendingStart = -1; _recent.Clear();
        _prevEndTs = long.MinValue;
    }

    public void MarkDiscontinuity()
    {
        CloseOpenSpan(interrupted: true);
        _haveAnchor = false;   // next Push re-anchors
    }

    public void Flush()
    {
        CloseOpenSpan(interrupted: true);
        _haveAnchor = false;
    }

    private void Feed(ReadOnlySpan<float> pcm)
    {
        int pos = 0;
        while (pos < pcm.Length)
        {
            int take = Math.Min(Win - _fill, pcm.Length - pos);
            pcm.Slice(pos, take).CopyTo(_win.AsSpan(_fill));
            _fill += take; pos += take; _sample += take;
            _lastSeenTs = TsOf(_sample);
            if (_fill < Win) continue;
            _fill = 0;
            long winStartTs = TsOf(_sample - Win);
            float p = _model.Predict(_win);
            LastProbability = p; WindowsProcessed++;
            WindowObserver?.Invoke(winStartTs, p);
            Step(winStartTs, p);
        }
    }

    private void Step(long winStartTs, float p)
    {
        long winEndTs = TsOf(_sample);
        if (!_inSpeech)
        {
            if (p >= _on)
            {
                if (_pendingStart < 0) { _pendingStart = winStartTs; _pendingBelow = 0; }
                _pendingBelow = 0;
                if (winEndTs - _pendingStart >= _o.MinSpeechMs) Begin(_pendingStart, winEndTs, p);
            }
            else if (_pendingStart >= 0)
            {
                // Tolerate one isolated dip (32 ms); two in a row cancels the candidate.
                if (p < _off && ++_pendingBelow >= 2) _pendingStart = -1;
            }
            return;
        }

        _probSum += p; _probCount++;
        _recent.Add((winStartTs, p));
        if (p >= _on)
        {
            _lastSpeechEndTs = winEndTs;
            _silenceStartTs = -1;
        }
        else if (p < _off && _silenceStartTs < 0)
        {
            _silenceStartTs = winStartTs;
        }
        else if (p >= _off && p < _on)
        {
            // Grey zone: neither confirms speech nor starts a silence run; an open silence run keeps counting.
        }

        if (_silenceStartTs >= 0 && winEndTs - _silenceStartTs >= _o.MinSilenceMs)
        {
            long end = Math.Min(_silenceStartTs + _o.PostPadMs, winEndTs);
            Emit(new SpeechEvent(SpeechEventKind.Ended, end, winEndTs, _spanStartTs, p,
                end - _spanStartTs, Mean()));
            _prevEndTs = end;
            ResetSpan();
            return;
        }
        if (winEndTs - _spanStartTs >= _o.MaxSpeechMs) { ForceSplit(winEndTs, p); return; }
        if (winEndTs - _lastOngoingTs >= _o.OngoingIntervalMs)
        {
            _lastOngoingTs = winEndTs;
            Emit(new SpeechEvent(SpeechEventKind.Ongoing, winEndTs, winEndTs, _spanStartTs, p));
        }
    }

    private void Begin(long speechStartTs, long nowTs, float p)
    {
        long start = Math.Max(speechStartTs - _o.PreRollMs, Math.Max(_prevEndTs, _anchorTs));
        _inSpeech = true; _pendingStart = -1;
        _spanStartTs = start; _lastSpeechEndTs = nowTs; _silenceStartTs = -1; _lastOngoingTs = nowTs;
        _probSum = 0; _probCount = 0; _recent.Clear();
        Emit(new SpeechEvent(SpeechEventKind.Started, start, nowTs, start, p));
    }

    private void ForceSplit(long nowTs, float p)
    {
        // Cut at the quietest window in the last SplitSearchMs; fall back to now.
        long cut = nowTs; float best = float.MaxValue;
        foreach (var (ts, pr) in _recent)
            if (ts >= nowTs - _o.SplitSearchMs && pr <= best) { best = pr; cut = ts + 32; }
        cut = Math.Max(cut, _spanStartTs + 1);
        Emit(new SpeechEvent(SpeechEventKind.Ended, cut, nowTs, _spanStartTs, p, cut - _spanStartTs, Mean(), ForcedSplit: true));
        _prevEndTs = cut;
        var carry = _recent.Where(r => r.ts >= cut).ToList();
        _spanStartTs = cut; _probSum = 0; _probCount = 0; _silenceStartTs = -1; _lastOngoingTs = nowTs;
        _recent.Clear();
        foreach (var c in carry) { _recent.Add(c); _probSum += c.p; _probCount++; }
        Emit(new SpeechEvent(SpeechEventKind.Started, cut, nowTs, cut, p));
    }

    private void CloseOpenSpan(bool interrupted)
    {
        if (_inSpeech)
        {
            long end = Math.Min(_silenceStartTs >= 0 ? _silenceStartTs + _o.PostPadMs : _lastSpeechEndTs + _o.PostPadMs, _lastSeenTs);
            end = Math.Max(end, _spanStartTs);
            Emit(new SpeechEvent(SpeechEventKind.Ended, end, _lastSeenTs, _spanStartTs, LastProbability,
                end - _spanStartTs, Mean(), Interrupted: interrupted));
            _prevEndTs = end;
        }
        ResetSpan();
        _pendingStart = -1;
        _fill = 0;   // drop partial window; discontinuous audio must not be glued together
    }

    private void ResetSpan()
    {
        _inSpeech = false; _silenceStartTs = -1; _recent.Clear(); _probSum = 0; _probCount = 0;
    }

    private float Mean() => _probCount == 0 ? 0 : (float)(_probSum / _probCount);
    private void Emit(SpeechEvent e) => SpeechChanged?.Invoke(e);

    public void Dispose()
    {
        if (_ownsModel) _model.Dispose();
    }
}
