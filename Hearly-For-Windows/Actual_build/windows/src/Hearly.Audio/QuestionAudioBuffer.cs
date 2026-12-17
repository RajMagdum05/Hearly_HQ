namespace Hearly.Audio;

/// <summary>Bounded, local 16 kHz, mono, signed 16-bit PCM. No files.</summary>
public sealed class QuestionAudioBuffer : IDisposable
{
    public const int SampleRate = 16000;
    public const int BytesPerSecond = SampleRate * 2;
    public const int MaximumSeconds = 60;
    public const int MaximumBytes = BytesPerSecond * MaximumSeconds;

    private readonly MemoryStream _data = new();
    public int Length => (int)_data.Length;
    public double DurationSeconds => (double)Length / BytesPerSecond;
    public bool IsFull => Length >= MaximumBytes;

    public void Append(ReadOnlySpan<byte> data)
    {
        var count = Math.Min(data.Length, MaximumBytes - Length) & ~1;
        if (count > 0) _data.Write(data[..count]);
    }

    public byte[] CopyPcm() => _data.ToArray();

    public void Dispose()
    {
        if (_data.TryGetBuffer(out var buffer))
            Array.Clear(buffer.Array!, buffer.Offset, buffer.Count);
        _data.Dispose();
    }
}
