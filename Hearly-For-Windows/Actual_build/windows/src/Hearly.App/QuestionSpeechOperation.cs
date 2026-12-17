using Hearly.Audio;

namespace Hearly.App;

/// <summary>An individual question owns its captured audio until transcription completes or cancels.</summary>
internal static class QuestionSpeechOperation
{
    internal static async Task<string> RunAsync(IAudioTranscriber provider, byte[] pcm, System.Threading.CancellationToken token,
        IAudioTranscriber? fallback = null, Action? onFallback = null)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            string text;
            try { text = await provider.TranscribeAsync(pcm, token).ConfigureAwait(false); }
            catch (TranscriptionException) when (fallback is not null && !token.IsCancellationRequested)
            {
                onFallback?.Invoke();
                text = await fallback.TranscribeAsync(pcm, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested(); // Even a provider that ignores cancellation must not publish.
            return text;
        }
        finally { Array.Clear(pcm); }
    }
}
