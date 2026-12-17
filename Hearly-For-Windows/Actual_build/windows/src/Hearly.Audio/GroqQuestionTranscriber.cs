using System.Net.Http.Headers;
using System.Text.Json;

namespace Hearly.Audio;

public sealed class GroqQuestionTranscriber(HttpClient http, string apiKey, SpeechRoute route) : IAudioTranscriber
{
    public const int MaxAudioBytes = 30 * 16000 * 2;
    private static readonly Uri Endpoint = new("https://api.groq.com/openai/v1/audio/transcriptions");

    public async Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pcm.Length is 0 or > MaxAudioBytes || (pcm.Length & 1) != 0)
            throw new TranscriptionException("Groq expects a microphone question of up to 30 seconds.");

        var wav = new byte[44 + pcm.Length];
        try
        {
            QuestionWave.Write(wav, pcm.Span);
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            var form = new MultipartFormDataContent();
            request.Content = form;
            var clip = new ByteArrayContent(wav);
            clip.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(clip, "file", "question.wav");
            form.Add(new StringContent("whisper-large-v3-turbo"), "model");
            form.Add(new StringContent("json"), "response_format");
            form.Add(new StringContent("0"), "temperature");
            form.Add(new StringContent("Hearly"), "prompt");
            if (route is SpeechRoute.English or SpeechRoute.HindiHinglish)
                form.Add(new StringContent(route == SpeechRoute.English ? "en" : "hi"), "language");

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException($"Groq returned HTTP {(int)response.StatusCode}.");

            using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: deadline.Token).ConfigureAwait(false);
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("text", out var transcript) || transcript.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(transcript.GetString()))
                throw new TranscriptionException("Groq did not return a transcript.");
            return transcript.GetString()!.Trim();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TranscriptionException("Groq transcription timed out.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or FormatException)
        {
            throw new TranscriptionException("Groq transcription is unavailable.");
        }
        finally { Array.Clear(wav); }
    }
}
