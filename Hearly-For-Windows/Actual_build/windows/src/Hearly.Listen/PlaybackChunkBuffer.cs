using System.Buffers.Binary;

namespace Hearly.Listen;

/// <summary>Owned short-lived mono PCM; Dispose clears the array.</summary>
public sealed record PlaybackChunk(AudioSource Source, DateTimeOffset StartUtc, DateTimeOffset EndUtc, byte[] Pcm) : IDisposable
{
    public Guid CaptureSessionId { get; init; }
    public long StartQpcTicks { get; init; }
    public long EndQpcTicks { get; init; }
    public bool Interrupted { get; init; }
    public bool ForcedSplit { get; init; }
    public bool GapBefore { get; init; }
    public void Dispose() => Array.Clear(Pcm);
}

/// <summary>Converts 44.1 kHz stereo loopback packets to 16 kHz mono in bounded 20-second chunks.
/// The sink must take ownership immediately; no disk or network access occurs here.</summary>
public sealed class PlaybackChunkBuffer(AudioSource source, Action<PlaybackChunk> sink, TimeProvider? clock = null) : IDisposable
{
    public const int SampleRate = PlaybackPcmNormalizer.SampleRate;
    public const int ChunkSeconds = 20;
    private readonly byte[] _buffer = new byte[SampleRate * ChunkSeconds * 2];
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly PlaybackPcmNormalizer _normalizer = new();
    private int _length, _peak;
    private DateTimeOffset _start;
    private bool _hasStart;
    private bool _disposed;

    public void Append(ReadOnlySpan<byte> stereo, bool discontinuity = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (stereo.Length % 4 != 0) throw new ArgumentException("Whole stereo frames required.", nameof(stereo));
        if (discontinuity) Reset();
        if (!_hasStart)
        {
            _start = _clock.GetUtcNow() - TimeSpan.FromSeconds((double)stereo.Length / 4 / ProcessLoopbackCapture.SampleRate);
            _hasStart = true;
        }
        Span<short> mono = stackalloc short[1024];
        try
        {
            while (!stereo.IsEmpty)
            {
                // Bound the scratch space even for large fixture packets.
                int bytes = Math.Min(stereo.Length, mono.Length * ProcessLoopbackCapture.FrameBytes);
                int written = _normalizer.Convert(stereo[..bytes], mono);
                foreach (short sample in mono[..written])
                {
                    _peak = Math.Max(_peak, Math.Abs((int)sample));
                    BinaryPrimitives.WriteInt16LittleEndian(_buffer.AsSpan(_length), sample);
                    _length += 2;
                    if (_length == _buffer.Length) Flush();
                }
                stereo = stereo[bytes..];
            }
        }
        finally { mono.Clear(); }
    }

    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_length == 0) return;
        var end = _start + TimeSpan.FromSeconds((double)_length / 2 / SampleRate);
        if (end > _clock.GetUtcNow()) end = _clock.GetUtcNow();
        // Exact/near digital silence is never queued. Speech detection is a later stage.
        if (_peak > 4)
        {
            var chunk = new PlaybackChunk(source, _start, end, _buffer.AsSpan(0, _length).ToArray());
            try { sink(chunk); }
            catch { chunk.Dispose(); throw; }
        }
        Array.Clear(_buffer);
        _length = _peak = 0;
        _start = end;
    }

    private void Reset()
    {
        Array.Clear(_buffer);
        _normalizer.Reset();
        _length = _peak = 0;
        _hasStart = false;
    }

    public void Dispose()
    {
        Reset();
        _disposed = true;
    }
}
