using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Hearly.Audio;

/// <summary>Gnani Vachana (Prisma v3.0) upload-based transcription with automatic language detection
/// across Indian languages and English. REST accepts at most 30 s per request, so longer questions
/// are sent in sequential chunks. No disk files, logging or automatic retries.
/// Only call with audio explicitly authorized for this provider.</summary>
public sealed class GnaniTranscriber : IAudioTranscriber, IDisposable
{
    public const string Model = "prisma-v3.0";
    public const int ChunkSeconds = 29;
    private static readonly Uri Endpoint = new("https://api.vachana.ai/stt/v3");
    private readonly string _apiKey;
    private readonly HttpClient _http;

    public GnaniTranscriber(string apiKey, HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("Configure GNANI_API_KEY before using cloud transcription.");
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

        int chunkBytes = QuestionAudioBuffer.BytesPerSecond * ChunkSeconds;
        var parts = new List<string>();
        for (int offset = 0; offset < pcm.Length; offset += chunkBytes)
        {
            var chunk = pcm.Slice(offset, Math.Min(chunkBytes, pcm.Length - offset));
            // Anything under ~0.1 s returns an empty transcript; skip such a tail instead of failing.
            if (chunk.Length < QuestionAudioBuffer.BytesPerSecond / 5 && parts.Count > 0) break;
            var text = await TranscribeChunkAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
        }
        if (parts.Count == 0)
            throw new TranscriptionException("No speech was transcribed. Please try again.");
        return string.Join(' ', parts);
    }

    private async Task<string> TranscribeChunkAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken)
    {
        byte[] wav = GroqTranscriber.EncodeWave(pcm.Span);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Add("X-API-Key-ID", _apiKey);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "audio_file", "question.wav");
            form.Add(new StringContent(Model), "model");
            form.Add(new StringContent("indic-auto"), "language_code");
            request.Content = form;
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Gnani authentication failed. Check your API key.",
                    HttpStatusCode.TooManyRequests => "Gnani rate limit reached. Try again shortly.",
                    _ when (int)response.StatusCode >= 500 => "Gnani is temporarily unavailable. Try again later.",
                    _ => $"Gnani rejected the transcription request (HTTP {(int)response.StatusCode})."
                });
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("transcript", out var text) || text.ValueKind != JsonValueKind.String)
                throw new TranscriptionException("Gnani returned an invalid transcript.");
            return text.GetString()?.Trim() ?? "";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TranscriptionException("Transcription timed out. Please try again.");
        }
        catch (HttpRequestException)
        {
            throw new TranscriptionException("Could not reach Gnani. Check your internet connection.");
        }
        catch (JsonException)
        {
            throw new TranscriptionException("Gnani returned an invalid transcript.");
        }
        finally
        {
            Array.Clear(wav);
        }
    }

    public void Dispose() => _http.Dispose();
}
