using System.Buffers.Binary;

namespace Hearly.Audio;

/// <summary>Amplitude of a completed PCM frame, with an explicit expiry when audio stops arriving.</summary>
public sealed class PcmAudioMeter
{
    public const int FreshnessMilliseconds = 120;
    private AudioLevel _last;
    private long _lastAt;
    private bool _hasFrame;

    public void Observe(ReadOnlySpan<byte> pcm, long timestampMilliseconds)
    {
        int samples = pcm.Length / 2;
        if (samples == 0) return;
        int peak = 0;
        double sumSquares = 0;
        for (int i = 0; i < samples; i++)
        {
            int sample = BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(i * 2, 2));
            peak = Math.Max(peak, Math.Abs(sample));
            sumSquares += (double)sample * sample;
        }
        _last = new AudioLevel(peak, Math.Sqrt(sumSquares / samples));
        _lastAt = timestampMilliseconds;
        _hasFrame = true;
    }

    public AudioLevel Read(long timestampMilliseconds) =>
        _hasFrame && timestampMilliseconds >= _lastAt && timestampMilliseconds - _lastAt <= FreshnessMilliseconds
            ? _last : default;

    public void Reset() { _hasFrame = false; _last = default; _lastAt = 0; }
}

public readonly record struct AudioLevel(int Peak, double Rms)
{
    // RMS reflects sustained voice energy; a smaller peak contribution keeps transients responsive.
    // This is a volume meter, not speech recognition or voice activity detection.
    public int VisualPeak => (int)Math.Round(Math.Clamp(Math.Max(Rms * 2.2, Peak * .45), 0, 32768));
}
