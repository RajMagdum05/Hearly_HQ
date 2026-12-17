namespace Hearly.Voice;

/// <summary>Language of the text to speak. Hindi covers Devanagari and romanised Hinglish.</summary>
public enum VoiceLanguage { English, Hindi }

/// <summary>Optional word alignment supplied by a speech engine, measured in seconds inside its clip.</summary>
public sealed record WordTiming(string Word, double Start, double End);

/// <summary>One synthesized clip: a 16-bit mono WAV file in memory.</summary>
public sealed record SpeechClip(byte[] Wav, TimeSpan Duration, string Engine, TimeSpan SynthesisTime,
    IReadOnlyList<WordTiming> Words);

/// <summary>Turns one sentence or short step of text into audio.</summary>
public interface ISpeechSynthesizer
{
    string Name { get; }
    Task<SpeechClip> SynthesizeAsync(string text, VoiceLanguage language, CancellationToken token = default);
}

public sealed class SpeechSynthesisException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Uses the primary engine and falls back to the second when the first fails or times out.</summary>
public sealed class FallbackSpeechSynthesizer(ISpeechSynthesizer primary, ISpeechSynthesizer fallback,
    TimeSpan primaryTimeout) : ISpeechSynthesizer
{
    public string Name => $"{primary.Name}+{fallback.Name}";

    /// <summary>Why the last request fell back, or null when the primary answered.</summary>
    public string? LastFallbackReason { get; private set; }

    public async Task<SpeechClip> SynthesizeAsync(string text, VoiceLanguage language, CancellationToken token = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(primaryTimeout);
        try
        {
            var clip = await primary.SynthesizeAsync(text, language, deadline.Token).ConfigureAwait(false);
            LastFallbackReason = null;
            return clip;
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            LastFallbackReason = ex is OperationCanceledException ? $"{primary.Name} timed out" : ex.Message;
            return await fallback.SynthesizeAsync(text, language, token).ConfigureAwait(false);
        }
    }
}
