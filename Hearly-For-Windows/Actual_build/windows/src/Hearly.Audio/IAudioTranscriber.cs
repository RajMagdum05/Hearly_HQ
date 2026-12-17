namespace Hearly.Audio;

/// <summary>Provider boundary for finalized 16 kHz, mono, signed 16-bit PCM.
/// Caller owns consent, source selection, input lifetime, and scheduling.</summary>
public interface IAudioTranscriber
{
    Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default);
}

public class TranscriptionException(string message) : Exception(message);

public sealed class LanguageRejectedException(string message) : TranscriptionException(message);
