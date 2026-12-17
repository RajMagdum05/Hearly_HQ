using System.Net;
using Hearly.Audio;

internal static class ProviderTranscriptionChecks
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }

    internal static async Task RunAsync()
    {
        // Gnani: header auth, form fields, chunking beyond 30 s, joined transcript.
        var seen = new List<(string Key, string Model, string Lang, int Bytes)>();
        var gnaniHandler = new Handler(async (request, token) =>
        {
            var parts = ((MultipartFormDataContent)request.Content!).ToDictionary(p => p.Headers.ContentDisposition!.Name!.Trim('"'));
            seen.Add((request.Headers.GetValues("X-API-Key-ID").Single(),
                await parts["model"].ReadAsStringAsync(token), await parts["language_code"].ReadAsStringAsync(token),
                (await parts["audio_file"].ReadAsByteArrayAsync(token)).Length - 44));
            Check(request.RequestUri!.AbsoluteUri == "https://api.vachana.ai/stt/v3", "Gnani endpoint");
            return await Reply($$"""{"transcript":" part {{seen.Count}} "}""");
        });
        using var gnani = new GnaniTranscriber("fixture-key", gnaniHandler);
        var pcm = new byte[QuestionAudioBuffer.BytesPerSecond * 40];
        Array.Fill(pcm, (byte)7);
        Check(await gnani.TranscribeAsync(pcm) == "part 1 part 2", "Gnani joins chunk transcripts");
        Check(seen.Count == 2 && seen.All(s => s.Key == "fixture-key" && s.Model == "prisma-v3.0" && s.Lang == "indic-auto"),
            "Gnani key header, model and automatic language");
        Check(seen[0].Bytes == QuestionAudioBuffer.BytesPerSecond * GnaniTranscriber.ChunkSeconds, "Gnani chunks stay under 30 s");
        var silent = new GnaniTranscriber("k", new Handler((_, _) => throw new InvalidOperationException("sent")));
        try { await silent.TranscribeAsync(new byte[32000]); Check(false, "silence rejected"); }
        catch (TranscriptionException) { Check(true, "Gnani never sends silent audio"); }

        // ElevenLabs: header auth, model, text extraction.
        var elevenHandler = new Handler(async (request, token) =>
        {
            var parts = ((MultipartFormDataContent)request.Content!).ToDictionary(p => p.Headers.ContentDisposition!.Name!.Trim('"'));
            Check(request.RequestUri!.AbsoluteUri == "https://api.elevenlabs.io/v1/speech-to-text" &&
                request.Headers.GetValues("xi-api-key").Single() == "fixture-key" &&
                await parts["model_id"].ReadAsStringAsync(token) == ElevenLabsTranscriber.Model, "ElevenLabs endpoint, key and model");
            return await Reply("""{"text":"  Hello there.  "}""");
        });
        using var eleven = new ElevenLabsTranscriber("fixture-key", elevenHandler);
        Check(await eleven.TranscribeAsync(new byte[] { 1, 0, 255, 255 }) == "Hello there.", "ElevenLabs transcript extracted");

        foreach (var code in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
        {
            using var bad = new GnaniTranscriber("k", new Handler((_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent("secret body") })));
            try { await bad.TranscribeAsync(new byte[] { 1, 0, 2, 0 }); Check(false, "error expected"); }
            catch (TranscriptionException ex) { Check(!ex.Message.Contains("secret"), $"Gnani {(int)code} gives a safe message"); }
        }
    }

    private static Task<HttpResponseMessage> Reply(string json) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }
}
