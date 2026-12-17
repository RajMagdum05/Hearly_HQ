using System.Diagnostics;
using System.Buffers.Binary;
using Hearly.Listen.Vad;

namespace Hearly.Listen;

/// <summary>An explicitly selected process identity. No automatic all-system fallback.</summary>
public sealed record AudioSource(int ProcessId, DateTime StartedUtc, string Label)
{
    public static AudioSource FromProcess(Process process) =>
        new(process.Id, process.StartTime.ToUniversalTime(), $"{process.ProcessName}  ({process.Id})");

    public static IReadOnlyList<AudioSource> ListApplications()
    {
        var result = new List<AudioSource>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && process.MainWindowHandle != IntPtr.Zero &&
                        !process.ProcessName.StartsWith("Hearly.", StringComparison.OrdinalIgnoreCase))
                        result.Add(FromProcess(process));
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            }
        }
        return result.OrderBy(s => s.Label, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

public readonly record struct AudioSnapshot(bool Started, long Frames, int Peak, int Discontinuities)
{
    public double CapturedSeconds => (double)Frames / ProcessLoopbackCapture.SampleRate;
}

/// <summary>Single cancellable capture worker with optional in-memory PCM sinks.</summary>
public sealed class SessionAudioMonitor
{
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private Task? _stopTask;
    private long _frames;
    private int _peak, _gaps, _started;
    private readonly PlaybackChunkBuffer? _chunks;
    private readonly PlaybackPcmStream? _normalized;
    private readonly PlaybackSpeechAnalysis? _speech;
    public AudioSource Source { get; }
    public Guid CaptureSessionId { get; } = Guid.NewGuid();
    public Task Completion { get; }

    public SessionAudioMonitor(AudioSource source, Action<PlaybackChunk>? onChunk = null,
        NormalizedPcmHandler? onNormalizedPcm = null, bool detectSpeech = false,
        Action<SpeechEvent>? onSpeech = null)
    {
        Source = source;
        _chunks = !detectSpeech && onChunk is not null ? new PlaybackChunkBuffer(source, onChunk) : null;
        _speech = detectSpeech ? new PlaybackSpeechAnalysis(source, onChunk, onSpeech, CaptureSessionId) : null;
        if (_speech is not null || onNormalizedPcm is not null)
            _normalized = new PlaybackPcmStream((pcm, gap, timestamp) =>
            {
                _speech?.Enqueue(pcm, gap, timestamp);
                onNormalizedPcm?.Invoke(pcm, gap, timestamp);
            });
        Completion = CaptureAsync();
    }

    private async Task CaptureAsync()
    {
        try
        {
            var capture = ProcessLoopbackCapture.CaptureUntilCancelledAsync(Source, Receive,
                () => Volatile.Write(ref _started, 1), _stop.Token);
            if (_speech is not null &&
                await Task.WhenAny(capture, _speech.Completion).ConfigureAwait(false) == _speech.Completion)
            {
                // Inference failure must stop capture as well, rather than
                // continue indefinitely with an unusable speech detector.
                _stop.Cancel();
                try { await capture.ConfigureAwait(false); }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
                await _speech.Completion.ConfigureAwait(false);
            }
            else await capture.ConfigureAwait(false);
        }
        finally
        {
            _chunks?.Dispose();
            _normalized?.Dispose();
            if (_speech is not null)
            {
                _speech.Complete();
                await _speech.Completion.ConfigureAwait(false);
            }
        }
    }

    private void Receive(ReadOnlySpan<byte> data, bool gap, ulong qpcPosition)
    {
        if (_stop.IsCancellationRequested) return;
        _chunks?.Append(data, gap);
        _normalized?.Push(data, gap, qpcPosition);
        Interlocked.Add(ref _frames, data.Length / ProcessLoopbackCapture.FrameBytes);
        if (gap) Interlocked.Increment(ref _gaps);
        int peak = 0;
        for (int i = 0; i < data.Length; i += 2)
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(data[i..])));
        int current;
        do
        {
            current = Volatile.Read(ref _peak);
            if (peak <= current) return;
        } while (Interlocked.CompareExchange(ref _peak, peak, current) != current);
    }

    public AudioSnapshot ReadSnapshot() =>
        new(Volatile.Read(ref _started) != 0, Interlocked.Read(ref _frames),
            Interlocked.Exchange(ref _peak, 0), Volatile.Read(ref _gaps));

    public SpeechActivitySnapshot? ReadSpeechSnapshot() => _speech?.ReadSnapshot();

    public Task InterruptAsync()
    {
        _speech?.Abort();
        return StopAsync();
    }

    public Task StopAsync()
    {
        lock (_gate) return _stopTask ??= StopCoreAsync();
    }

    private async Task StopCoreAsync()
    {
        _stop.Cancel();
        try { await Completion.ConfigureAwait(false); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        finally { _stop.Dispose(); }
    }
}

