using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Hearly.Audio;

/// <summary>Groq upload-based transcription. No disk files, logging or automatic retries.
/// Only call with audio explicitly authorized for this provider.</summary>
public sealed class GroqTranscriber : IAudioTranscriber, IDisposable
{
    public const string Model = "whisper-large-v3-turbo";
    private static readonly Uri Endpoint = new("https://api.groq.com/openai/v1/audio/transcriptions");
    private readonly string _apiKey;
    private readonly HttpClient _http;

    public GroqTranscriber(string apiKey, HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("Configure GROQ_API_KEY before using cloud transcription.");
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

        byte[] wav = EncodeWave(pcm.Span);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "question.wav");
            form.Add(new StringContent(Model), "model");
            form.Add(new StringContent("json"), "response_format");
            form.Add(new StringContent("0"), "temperature");
            // Omit language to permit automatic language selection.
            request.Content = form;
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new TranscriptionException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Groq authentication failed. Check your API key.",
                    HttpStatusCode.TooManyRequests => "Groq rate limit reached. Try again shortly.",
                    _ when (int)response.StatusCode >= 500 => "Groq is temporarily unavailable. Try again later.",
                    _ => $"Groq rejected the transcription request (HTTP {(int)response.StatusCode})."
                });
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (json.RootElement.ValueKind != JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String)
                throw new TranscriptionException("Groq returned an invalid transcript.");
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
            throw new TranscriptionException("Could not reach Groq. Check your internet connection.");
        }
        catch (JsonException)
        {
            throw new TranscriptionException("Groq returned an invalid transcript.");
        }
        finally
        {
            Array.Clear(wav);
        }
    }

    internal static byte[] EncodeWave(ReadOnlySpan<byte> pcm)
    {
        var wav = new byte[44 + pcm.Length];
        var header = wav.AsSpan(0, 44);
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], wav.Length - 8);
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], QuestionAudioBuffer.SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], QuestionAudioBuffer.BytesPerSecond);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], 16);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], pcm.Length);
        pcm.CopyTo(wav.AsSpan(44));
        return wav;
    }

    public void Dispose() => _http.Dispose();
}
