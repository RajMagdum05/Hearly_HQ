using System.Buffers.Binary;
using System.Diagnostics;

namespace Hearly.Listen;

/// <summary>Streaming 44.1 kHz stereo PCM16 to 16 kHz mono PCM16.
/// Keeps the fractional sample position across packet boundaries.</summary>
public sealed class PlaybackPcmNormalizer
{
    public const int SampleRate = 16000;
    private const int InputRate = ProcessLoopbackCapture.SampleRate;
    private int _phase;
    private long _weightedSum;

    public int Convert(ReadOnlySpan<byte> stereo, Span<short> mono)
    {
        if (stereo.Length % ProcessLoopbackCapture.FrameBytes != 0)
            throw new ArgumentException("Whole stereo frames required.", nameof(stereo));
        int frames = stereo.Length / ProcessLoopbackCapture.FrameBytes;
        int required = (int)((_phase + (long)frames * SampleRate) / InputRate);
        if (mono.Length < required)
            throw new ArgumentException("Output span is too short.", nameof(mono));

        int written = 0;
        for (int i = 0; i < stereo.Length; i += ProcessLoopbackCapture.FrameBytes)
        {
            int sample = (BinaryPrimitives.ReadInt16LittleEndian(stereo[i..]) +
                          (int)BinaryPrimitives.ReadInt16LittleEndian(stereo[(i + 2)..])) / 2;

            // Average the input samples in proportion to how much of each
            // output sample interval they occupy.
            int weight = Math.Min(SampleRate, InputRate - _phase);
            _weightedSum += (long)sample * weight;
            _phase += weight;
            if (_phase != InputRate) continue;

            mono[written++] = (short)(_weightedSum / InputRate);
            _phase = SampleRate - weight;
            _weightedSum = (long)sample * _phase;
        }
        return written;
    }

    public void Reset()
    {
        _phase = 0;
        _weightedSum = 0;
    }
}

/// <summary>The sample span is borrowed and valid only during the callback.
/// Timestamp is the first output sample on the system QPC clock, in 100 ns units.</summary>
public delegate void NormalizedPcmHandler(ReadOnlySpan<short> mono, bool discontinuity, long startQpcTicks);

/// <summary>Normalizes native loopback packets while preserving capture timing.
/// No storage or network access. One instance per source/capture run.</summary>
public sealed class PlaybackPcmStream(NormalizedPcmHandler sink) : IDisposable
{
    private static readonly long GapToleranceTicks = TimeSpan.FromMilliseconds(100).Ticks;
    private readonly PlaybackPcmNormalizer _normalizer = new();
    private readonly short[] _mono = new short[PlaybackPcmNormalizer.SampleRate];
    private long _anchorTicks;
    private long _inputFrames;
    private long _outputSamples;
    private bool _hasAnchor;
    private bool _pendingDiscontinuity;
    private bool _disposed;

    public void Push(ReadOnlySpan<byte> stereo, bool discontinuity, ulong qpcPosition)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (stereo.Length % ProcessLoopbackCapture.FrameBytes != 0 || stereo.Length >
            ProcessLoopbackCapture.SampleRate * ProcessLoopbackCapture.FrameBytes)
            throw new ArgumentException("Expected at most one second of whole stereo frames.", nameof(stereo));

        int frames = stereo.Length / ProcessLoopbackCapture.FrameBytes;
        bool timestampValid = qpcPosition > 0 && qpcPosition <= long.MaxValue;
        long packetTicks = timestampValid ? (long)qpcPosition :
            Stopwatch.GetElapsedTime(0).Ticks - SampleTicks(frames, ProcessLoopbackCapture.SampleRate);
        long expectedTicks = _anchorTicks + SampleTicks(_inputFrames, ProcessLoopbackCapture.SampleRate);
        bool timestampJump = _hasAnchor && timestampValid &&
            Math.Abs(packetTicks - expectedTicks) > GapToleranceTicks;
        if (!_hasAnchor || discontinuity || timestampJump || !timestampValid)
        {
            _normalizer.Reset();
            _anchorTicks = packetTicks;
            _inputFrames = _outputSamples = 0;
            _pendingDiscontinuity |= discontinuity || timestampJump || !timestampValid;
            _hasAnchor = true;
        }

        int written = _normalizer.Convert(stereo, _mono);
        _inputFrames += frames;
        if (written == 0) return;

        long startTicks = _anchorTicks + SampleTicks(_outputSamples, PlaybackPcmNormalizer.SampleRate);
        _outputSamples += written;
        try { sink(_mono.AsSpan(0, written), _pendingDiscontinuity, startTicks); }
        finally
        {
            _mono.AsSpan(0, written).Clear();
            _pendingDiscontinuity = false;
        }
    }

    private static long SampleTicks(long samples, int rate) =>
        samples / rate * TimeSpan.TicksPerSecond + samples % rate * TimeSpan.TicksPerSecond / rate;

    public void Dispose()
    {
        Array.Clear(_mono);
        _normalizer.Reset();
        _disposed = true;
    }
}
