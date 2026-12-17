using System.Threading.Channels;
using Hearly.Listen.Vad;

namespace Hearly.Listen;

public readonly record struct SpeechActivitySnapshot(
    bool Ready, bool InSpeech, long StartedSpans, long CompletedSpans, long DroppedPackets,
    long ProducedChunks, long LastChunkDurationMs)
{
    public long AnalyzedPackets { get; init; }
    public long LastAnalyzedTick { get; init; }
}

/// <summary>Bounded, in-memory bridge between the capture callback and CPU speech detection.
/// One worker owns the model and its recurrent state for the selected source.</summary>
public sealed class PlaybackSpeechAnalysis
{
    // Background transcription works on whole thoughts, not sentences: each STT call costs a fixed
    // language-ID pass over a padded 30 s window, so short pauses stay inside one chunk and a
    // chunk is capped at 20 s to keep the transcript delay bounded.
    public const int ChunkMinSilenceMs = 1000;
    public const int ChunkMaxMs = 20_000;
    private const int FirstChunkMaxMs = 10_000;
    public const int ChunkMinSpeechMs = 600;

    private sealed record Packet(short[] Samples, bool Gap, long Timestamp);
    private readonly Channel<Packet> _packets = Channel.CreateBounded<Packet>(
        new BoundedChannelOptions(384)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });
    private readonly Action<SpeechEvent>? _onSpeech;
    private readonly Action<PlaybackChunk>? _onChunk;
    private readonly AudioSource _source;
    private readonly Guid? _captureSessionId;
    private bool _pendingGap;
    private int _discardPending;
    private int _ready, _inSpeech;
    private long _lastAnalyzedTick;
    private long _started, _ended, _dropped, _produced, _lastChunkDurationMs, _analyzedPackets;

    public Task Completion { get; }

    public PlaybackSpeechAnalysis(AudioSource source, Action<PlaybackChunk>? onChunk = null,
        Action<SpeechEvent>? onSpeech = null, Guid? captureSessionId = null)
    {
        _source = source;
        _captureSessionId = captureSessionId;
        _onChunk = onChunk;
        _onSpeech = onSpeech;
        Completion = Task.Run(DetectAsync);
    }

    // Called on the capture thread. No inference or blocking wait here.
    public void Enqueue(ReadOnlySpan<short> samples, bool gap, long startQpcTicks)
    {
        if (samples.IsEmpty || Volatile.Read(ref _discardPending) != 0) return;
        var packet = new Packet(samples.ToArray(), gap || _pendingGap, startQpcTicks);
        if (_packets.Writer.TryWrite(packet))
        {
            _pendingGap = false;
            return;
        }
        Array.Clear(packet.Samples);
        Interlocked.Increment(ref _dropped);
        _pendingGap = true;
    }

    public void Complete() => _packets.Writer.TryComplete();

    internal void Abort()
    {
        Volatile.Write(ref _discardPending, 1);
        Complete();
    }

    public SpeechActivitySnapshot ReadSnapshot() => new(
        Volatile.Read(ref _ready) != 0, Volatile.Read(ref _inSpeech) != 0,
        Interlocked.Read(ref _started), Interlocked.Read(ref _ended), Interlocked.Read(ref _dropped),
        Interlocked.Read(ref _produced), Interlocked.Read(ref _lastChunkDurationMs))
    {
        AnalyzedPackets = Interlocked.Read(ref _analyzedPackets),
        LastAnalyzedTick = Volatile.Read(ref _lastAnalyzedTick)
    };

    private async Task DetectAsync()
    {
        try
        {
            using var chunks = new SpeechChunkBuffer(_source, OnChunk, _captureSessionId);
            const int detectorWindowMs = SileroVadModel.WindowSamples * 1000 / SileroVadModel.SampleRate;
            var options = new SpeechDetectorOptions
            {
                MinSilenceMs = ChunkMinSilenceMs,
                MinSpeechMs = ChunkMinSpeechMs,
                // Get the first verified transcript sooner so the opening slide can enter history.
                MaxSpeechMs = FirstChunkMaxMs - detectorWindowMs
            };
            using var detector = new SpeechDetector(options);
            detector.SpeechChanged += chunks.OnSpeech;
            detector.SpeechChanged += OnSpeech;
            detector.SpeechChanged += UseNormalChunkLimit;
            void UseNormalChunkLimit(SpeechEvent speech)
            {
                if (speech.Kind != SpeechEventKind.Ended) return;
                options.MaxSpeechMs = ChunkMaxMs - detectorWindowMs;
                detector.SpeechChanged -= UseNormalChunkLimit;
            }
            Volatile.Write(ref _ready, 1);
            await foreach (var packet in _packets.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                try
                {
                    if (Volatile.Read(ref _discardPending) != 0) break;
                    bool discontinuity = packet.Gap || (chunks.ExpectedNextQpcTicks is long expected &&
                        expected != packet.Timestamp);
                    if (chunks.ExpectedNextQpcTicks is null || discontinuity)
                    {
                        if (discontinuity) detector.MarkDiscontinuity();
                        chunks.StartRun(packet.Timestamp, discontinuity);
                    }
                    chunks.Append(packet.Samples);
                    detector.Push(packet.Samples, packet.Timestamp / TimeSpan.TicksPerMillisecond);
                    Volatile.Write(ref _lastAnalyzedTick, Environment.TickCount64);
                    Interlocked.Increment(ref _analyzedPackets);
                    chunks.TrimAfterDetection();
                }
                finally { Array.Clear(packet.Samples); }
            }
            if (Volatile.Read(ref _discardPending) == 0) detector.Flush();
        }
        finally
        {
            _packets.Writer.TryComplete();
            while (_packets.Reader.TryRead(out var pending)) Array.Clear(pending.Samples);
            Volatile.Write(ref _inSpeech, 0);
            Volatile.Write(ref _ready, 0);
        }
    }

    private void OnChunk(PlaybackChunk chunk)
    {
        if (Volatile.Read(ref _discardPending) != 0)
        {
            chunk.Dispose();
            return;
        }
        Interlocked.Increment(ref _produced);
        Interlocked.Exchange(ref _lastChunkDurationMs,
            (chunk.EndQpcTicks - chunk.StartQpcTicks) / TimeSpan.TicksPerMillisecond);
        // Phase 1A has no configured transcript consumer. Discard the audio
        // immediately after recording aggregate metadata in that case.
        if (_onChunk is null) chunk.Dispose();
        else _onChunk(chunk);
    }

    private void OnSpeech(SpeechEvent speech)
    {
        if (speech.Kind == SpeechEventKind.Started)
        {
            Interlocked.Increment(ref _started);
            Volatile.Write(ref _inSpeech, 1);
        }
        else if (speech.Kind == SpeechEventKind.Ended)
        {
            Interlocked.Increment(ref _ended);
            Volatile.Write(ref _inSpeech, 0);
        }
        _onSpeech?.Invoke(speech);
    }
}
