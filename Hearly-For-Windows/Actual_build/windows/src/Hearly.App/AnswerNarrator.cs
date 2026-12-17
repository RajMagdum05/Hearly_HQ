using System.IO;
using System.Media;
using Hearly.Voice;

namespace Hearly.App;

/// <summary>Speaks Hearly's replies with local TTS (Kokoro ONNX, Chatterbox fallback), one sentence at a time.
/// The next sentence is synthesized while the current one plays. Audio plays inside Hearly's own process,
/// so Hearly's speaking-app capture never records it.</summary>
internal sealed class AnswerNarrator : IDisposable
{
    private readonly LocalTtsWorker _chatterbox = new("chatterbox");
    private readonly LocalTtsWorker _kokoro = new("kokoro");
    private readonly FallbackSpeechSynthesizer _voice;
    private readonly object _lock = new();
    private CancellationTokenSource? _current;
    private SoundPlayer? _player;

    public AnswerNarrator()
    {
        // Keep the lightweight local voice warm; start the larger fallback only when needed.
        _voice = new FallbackSpeechSynthesizer(_kokoro, _chatterbox, TimeSpan.FromSeconds(90));
    }

    public static bool Available => TtsRuntime.Installed;

    /// <summary>Loads the primary model in the background so the first answer does not wait for a cold start.</summary>
    public void WarmUp()
    {
        if (!Available) return;
        _ = _kokoro.WarmUpAsync().ContinueWith(t => WakeLog.Write($"voice: kokoro warm-up {Describe(t, _kokoro)}"),
            TaskScheduler.Default);
    }

    private static string Describe(Task t, LocalTtsWorker w) =>
        t.IsCompletedSuccessfully ? $"ready in {w.LoadTime?.TotalSeconds:0.0} s; python={w.RuntimePath}; model={w.ModelPath}" : $"failed: {t.Exception?.GetBaseException().Message}";

    public void Speak(string text)
    {
        Stop();
        if (!Available) return;
        var sentences = SpokenText.Sentences(text);
        if (sentences.Count == 0) return;
        var cts = new CancellationTokenSource();
        lock (_lock) _current = cts;
        _ = Task.Run(() => RunAsync(sentences, cts.Token));
    }

    public void Stop()
    {
        CancellationTokenSource? previous;
        SoundPlayer? player;
        lock (_lock)
        {
            previous = _current;
            _current = null;
            player = _player;
        }
        previous?.Cancel();
        try { player?.Stop(); } catch (InvalidOperationException) { }
    }

    private async Task RunAsync(IReadOnlyList<string> sentences, CancellationToken token)
    {
        try
        {
            Task<SpeechClip> next = Synthesize(sentences[0], token);
            for (int i = 0; i < sentences.Count; i++)
            {
                var clip = await next.ConfigureAwait(false);
                if (_voice.LastFallbackReason is { } reason) WakeLog.Write($"voice: fell back to Chatterbox ({reason})");
                if (i + 1 < sentences.Count) next = Synthesize(sentences[i + 1], token); // prefetch while playing
                token.ThrowIfCancellationRequested();
                Play(clip, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { WakeLog.Write($"voice: narration stopped: {ex.Message}"); }
    }

    private Task<SpeechClip> Synthesize(string sentence, CancellationToken token) =>
        _voice.SynthesizeAsync(sentence, SpokenText.LanguageOf(sentence), token);

    private void Play(SpeechClip clip, CancellationToken token)
    {
        using var player = new SoundPlayer(new MemoryStream(clip.Wav));
        lock (_lock)
        {
            if (token.IsCancellationRequested) return;
            _player = player;
        }
        try { player.PlaySync(); }
        finally { lock (_lock) if (ReferenceEquals(_player, player)) _player = null; }
    }

    public void Dispose()
    {
        Stop();
        _chatterbox.Dispose();
        _kokoro.Dispose();
    }
}
