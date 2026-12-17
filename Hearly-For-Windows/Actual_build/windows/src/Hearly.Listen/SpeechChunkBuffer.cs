using System.Diagnostics;
using System.Runtime.InteropServices;
using Hearly.Listen.Vad;

namespace Hearly.Listen;

/// <summary>Retains the PCM needed to materialize Silero's padded speech spans.
/// All samples are owned in memory and cleared when discarded.</summary>
public sealed class SpeechChunkBuffer(AudioSource source, Action<PlaybackChunk> sink, Guid? sessionId = null) : IDisposable
{
    public const int SampleRate = PlaybackPcmNormalizer.SampleRate;
    public const int MaxSpeechMs = 30_000;
    // One second is the maximum native packet size. Keep additional room
    // for samples that arrive before the VAD emits a boundary.
    private const int Capacity = 32 * SampleRate;
    private const int IdleTail = 2 * SampleRate;
    private const int SampleTicks = (int)(TimeSpan.TicksPerSecond / SampleRate);
    private readonly short[] _ring = new short[Capacity];
    private readonly Guid _sessionId = sessionId ?? Guid.NewGuid();
    private readonly DateTimeOffset _qpcUtcOrigin = DateTimeOffset.UtcNow - Stopwatch.GetElapsedTime(0);
    private long _anchorTicks;
    private long _retainedStart, _written;
    private long? _speechStart;
    private bool _gapBefore;
    private bool _disposed;

    public long? ExpectedNextQpcTicks { get; private set; }

    // Call only after the old run's detector has closed its active span.
    public void StartRun(long startQpcTicks, bool gap)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Array.Clear(_ring);
        _retainedStart = _written = 0;
        _speechStart = null;
        _anchorTicks = startQpcTicks;
        _gapBefore = gap;
        ExpectedNextQpcTicks = startQpcTicks;
    }

    public void Append(ReadOnlySpan<short> samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ExpectedNextQpcTicks is null)
            throw new InvalidOperationException("Start the timed run before appending PCM.");
        if (samples.Length > Capacity) throw new ArgumentException("Packet exceeds capacity.", nameof(samples));

        TrimBefore(Math.Max(_retainedStart, _written + samples.Length - Capacity));
        int position = (int)(_written % Capacity);
        int first = Math.Min(samples.Length, Capacity - position);
        samples[..first].CopyTo(_ring.AsSpan(position));
        samples[first..].CopyTo(_ring);
        _written += samples.Length;
        ExpectedNextQpcTicks = _anchorTicks + _written * SampleTicks;
    }

    // VAD uses the first packet timestamp truncated to integer milliseconds.
    // Convert its boundary offsets back to exact sample positions on that run.
    public void OnSpeech(SpeechEvent speech)
    {
        if (speech.Kind == SpeechEventKind.Started)
        {
            _speechStart = ToSample(speech.SpanStartTs);
            return;
        }
        if (speech.Kind != SpeechEventKind.Ended) return;

        long requestedStart = ToSample(speech.SpanStartTs);
        long start = Math.Max(requestedStart, _retainedStart);
        long end = Math.Min(ToSample(speech.TsMs), _written);
        _speechStart = null;
        if (end <= start) return;

        int length = checked((int)(end - start));
        var pcm = new byte[length * sizeof(short)];
        int position = (int)(start % Capacity);
        int first = Math.Min(length, Capacity - position);
        MemoryMarshal.AsBytes(_ring.AsSpan(position, first)).CopyTo(pcm);
        MemoryMarshal.AsBytes(_ring.AsSpan(0, length - first)).CopyTo(pcm.AsSpan(first * sizeof(short)));
        long startTicks = _anchorTicks + start * SampleTicks;
        long endTicks = _anchorTicks + end * SampleTicks;
        var chunk = new PlaybackChunk(source, CaptureClock.FromQpcTicks(startTicks),
            CaptureClock.FromQpcTicks(endTicks), pcm)
        {
            CaptureSessionId = _sessionId,
            StartQpcTicks = startTicks,
            EndQpcTicks = endTicks,
            Interrupted = speech.Interrupted,
            ForcedSplit = speech.ForcedSplit,
            GapBefore = _gapBefore || start > requestedStart
        };
        _gapBefore = false;
        try { sink(chunk); }
        catch { chunk.Dispose(); throw; }
        // A forced split can immediately start another span at this exact end.
        TrimBefore(end);
    }

    public void TrimAfterDetection()
    {
        long keepFrom = _speechStart ?? Math.Max(0, _written - IdleTail);
        TrimBefore(Math.Clamp(keepFrom, _retainedStart, _written));
    }

    private long ToSample(long milliseconds) =>
        (milliseconds - _anchorTicks / TimeSpan.TicksPerMillisecond) * (SampleRate / 1000);

    private void TrimBefore(long end)
    {
        int count = checked((int)(end - _retainedStart));
        int position = (int)(_retainedStart % Capacity);
        int first = Math.Min(count, Capacity - position);
        _ring.AsSpan(position, first).Clear();
        _ring.AsSpan(0, count - first).Clear();
        _retainedStart = end;
    }

    public void Dispose()
    {
        Array.Clear(_ring);
        ExpectedNextQpcTicks = null;
        _disposed = true;
    }
}
