using System.Net.Http.Headers;
using System.Text.Json;

namespace Hearly.Audio;

/// <summary>Uploads a single finalized microphone question as an in-memory WAV.</summary>
public sealed class GnaniQuestionTranscriber(HttpClient http, string apiKey, SpeechRoute route) : IAudioTranscriber
{
    private const int SampleRate = 16000, BytesPerSample = 2;
    public const int MaxAudioBytes = 30 * SampleRate * BytesPerSample;
    private static readonly Uri Endpoint = new("https://api.vachana.ai/stt/v3");

    public async Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pcm.Length is 0 or > MaxAudioBytes || (pcm.Length & 1) != 0)
            throw new TranscriptionException("Gnani expects a microphone recording of up to 30 seconds.");

        var wav = new byte[44 + pcm.Length];
        try
        {
            QuestionWave.Write(wav, pcm.Span);
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Add("X-API-Key-ID", apiKey);
            var form = new MultipartFormDataContent();
            request.Content = form;
            var clip = new ByteArrayContent(wav);
            clip.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(clip, "audio_file", "question.wav");
            form.Add(new StringContent("prisma-v3.0"), "model");
            form.Add(new StringContent(route switch
            {
                SpeechRoute.English => "en-IN",
                SpeechRoute.HindiHinglish => "hi-IN,en-IN",
                _ => "indic-auto"
            }), "language_code");
            form.Add(new StringContent("transliterate"), "format");

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException($"Gnani returned HTTP {(int)response.StatusCode}.");

            using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: deadline.Token).ConfigureAwait(false);
            var result = json.RootElement;
            if (result.ValueKind != JsonValueKind.Object ||
                !result.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
                (result.TryGetProperty("truncated", out var truncated) && truncated.ValueKind == JsonValueKind.True) ||
                !result.TryGetProperty("transcript", out var transcript) || transcript.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(transcript.GetString()))
                throw new TranscriptionException("Gnani did not return a complete transcript.");

            return transcript.GetString()!.Trim();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TranscriptionException("Gnani transcription timed out.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or FormatException)
        {
            throw new TranscriptionException("Gnani transcription is unavailable.");
        }
        finally
        {
            Array.Clear(wav);
        }
    }
}
