using System.Net;
using System.Text.Json;

namespace Hearly.Audio;

/// <summary>ElevenLabs Scribe upload-based transcription. No disk files, logging or automatic retries.
/// Only call with audio explicitly authorized for this provider.</summary>
public sealed class ElevenLabsTranscriber : IAudioTranscriber, IDisposable
{
    public const string Model = "scribe_v1";
    private static readonly Uri Endpoint = new("https://api.elevenlabs.io/v1/speech-to-text");
    private readonly string _apiKey;
    private readonly HttpClient _http;

    public ElevenLabsTranscriber(string apiKey, HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("Configure ELEVENLABS_API_KEY before using cloud transcription.");
        _apiKey = apiKey.Trim();
        _http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 1024 * 1024
        };
    }

    public async Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pcm.IsEmpty || (pcm.Length & 1) != 0 || pcm.Length > QuestionAudioBuffer.MaximumBytes)
            throw new ArgumentException("Expected non-empty, whole PCM samples within the 60-second limit.");
        if (pcm.Span.IndexOfAnyExcept((byte)0) < 0)
            throw new TranscriptionException("No sound captured. Please try speaking again.");

        byte[] wav = GroqTranscriber.EncodeWave(pcm.Span);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Add("xi-api-key", _apiKey);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "question.wav");
            form.Add(new StringContent(Model), "model_id");
            form.Add(new StringContent("false"), "tag_audio_events");
            // Language is omitted so Scribe detects it automatically.
            request.Content = form;
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "ElevenLabs authentication failed. Check your API key.",
                    HttpStatusCode.TooManyRequests => "ElevenLabs rate limit reached. Try again shortly.",
                    _ when (int)response.StatusCode >= 500 => "ElevenLabs is temporarily unavailable. Try again later.",
                    _ => $"ElevenLabs rejected the transcription request (HTTP {(int)response.StatusCode})."
                });
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String)
                throw new TranscriptionException("ElevenLabs returned an invalid transcript.");
            var transcript = text.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(transcript))
                throw new TranscriptionException("No speech was transcribed. Please try again.");
            cancellationToken.ThrowIfCancellationRequested();
            return transcript;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TranscriptionException("Transcription timed out. Please try again.");
        }
        catch (HttpRequestException)
        {
            throw new TranscriptionException("Could not reach ElevenLabs. Check your internet connection.");
        }
        catch (JsonException)
        {
            throw new TranscriptionException("ElevenLabs returned an invalid transcript.");
        }
        finally
        {
            Array.Clear(wav);
        }
    }

    public void Dispose() => _http.Dispose();
}
