using System.Net;
using System.Net.Http;
using Hearly.App;
using Hearly.Audio;

internal static class GroqQuestionChecks
{
    internal static async Task RunAsync()
    {
        int calls = 0;
        var status = HttpStatusCode.OK;
        using var http = new HttpClient(new Stub(async (request, token) =>
        {
            calls++;
            Check(request.RequestUri?.AbsoluteUri == "https://api.groq.com/openai/v1/audio/transcriptions" &&
                request.Method == HttpMethod.Post && request.Headers.Authorization?.Scheme == "Bearer" &&
                request.Headers.Authorization.Parameter == "fixture-key", "Groq uses the configured bearer key and transcription endpoint");
            var form = ((MultipartFormDataContent)request.Content!).ToDictionary(
                part => part.Headers.ContentDisposition!.Name!.Trim('"'));
            var wav = await form["file"].ReadAsByteArrayAsync(token);
            Check(wav.AsSpan().StartsWith("RIFF"u8) && wav.AsSpan(44).SequenceEqual(new byte[] { 1, 2 }) &&
                form["file"].Headers.ContentType?.MediaType == "audio/wav",
                "Groq receives one in-memory WAV with the original PCM");
            Check(!form.ContainsKey("language") && await form["model"].ReadAsStringAsync(token) == "whisper-large-v3-turbo" &&
                await form["prompt"].ReadAsStringAsync(token) == "Hearly",
                "Groq detects the language automatically and receives the Hearly spelling hint");
            return new HttpResponseMessage(status) { Content = new StringContent("""{"text":"What did Hearly capture?"}""") };
        }));
        var provider = new GroqQuestionTranscriber(http, "fixture-key", SpeechRoute.Automatic);
        byte[] pcm = [1, 2];
        Check(await QuestionSpeechOperation.RunAsync(provider, pcm, default) == "What did Hearly capture?" &&
            pcm.All(value => value == 0), "Groq response is read and microphone PCM is cleared");

        status = HttpStatusCode.ServiceUnavailable;
        pcm = [1, 2];
        Check(await QuestionSpeechOperation.RunAsync(provider, pcm, default, new Local()) == "local" &&
            pcm.All(value => value == 0), "A failed Groq request falls back locally and clears PCM");
        try
        {
            await provider.TranscribeAsync(new byte[GroqQuestionTranscriber.MaxAudioBytes + 2]);
            throw new InvalidOperationException("Expected length rejection");
        }
        catch (TranscriptionException) { Check(calls == 2, "Over-limit questions do not reach Groq"); }
    }

    private static void Check(bool okay, string name)
    {
        if (!okay) throw new InvalidOperationException(name);
        Console.WriteLine("PASS: " + name);
    }

    private sealed class Local : IAudioTranscriber
    {
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken) =>
            Task.FromResult("local");
    }

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
