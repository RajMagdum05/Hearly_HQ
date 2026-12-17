using System.Buffers.Binary;
using System.Net;
using System.Text;
using Hearly.Audio;

internal static class GroqTranscriptionChecks
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }

    internal static async Task RunAsync()
    {
        byte[] pcm = [1, 0, 255, 255, 128, 0];
        var handler = new FakeHandler(async (request, token) =>
        {
            Check(request.Method == HttpMethod.Post && request.RequestUri!.AbsoluteUri ==
                "https://api.groq.com/openai/v1/audio/transcriptions", "Groq endpoint");
            Check(request.Headers.Authorization?.Scheme == "Bearer" &&
                request.Headers.Authorization.Parameter == "fixture-key", "Bearer authentication");
            var parts = ((MultipartFormDataContent)request.Content!).ToDictionary(
                part => part.Headers.ContentDisposition!.Name!.Trim('"'));
            Check(await parts["model"].ReadAsStringAsync(token) == GroqTranscriber.Model &&
                await parts["response_format"].ReadAsStringAsync(token) == "json" &&
                await parts["temperature"].ReadAsStringAsync(token) == "0" &&
                !parts.ContainsKey("language"), "Model and automatic language parameters");
            Check(parts["file"].Headers.ContentType?.MediaType == "audio/wav", "WAV MIME type");
            var wav = await parts["file"].ReadAsByteArrayAsync(token);
            Check(Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" &&
                Encoding.ASCII.GetString(wav, 8, 8) == "WAVEfmt " &&
                BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)) == wav.Length - 8 &&
                BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20)) == 1 &&
                BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)) == 1 &&
                BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)) == 16000 &&
                BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28)) == 32000 &&
                BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)) == 16 &&
                BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)) == pcm.Length &&
                pcm.SequenceEqual(wav[44..]), "Valid mono PCM WAV and original audio bytes");
            return Reply(HttpStatusCode.OK, """{"text":"  Explain sliding window.  "}""");
        });
        using var transcriber = new GroqTranscriber("fixture-key", handler);
        Check(await transcriber.TranscribeAsync(pcm) == "Explain sliding window.", "Actual response text extracted");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Expect<OperationCanceledException>(() => transcriber.TranscribeAsync(pcm, cancelled.Token));
        await Expect<ArgumentException>(() => transcriber.TranscribeAsync(new byte[3]));
        await Expect<ArgumentException>(() => transcriber.TranscribeAsync(Array.Empty<byte>()));
        await Expect<ArgumentException>(() => transcriber.TranscribeAsync(new byte[QuestionAudioBuffer.MaximumBytes + 2]));
        await Expect<TranscriptionException>(() => transcriber.TranscribeAsync(new byte[32000]));
        Check(handler.Calls == 1, "Invalid, silent or pre-cancelled audio never sent");

        foreach (var item in new[] {
            (HttpStatusCode.Unauthorized, "sensitive server body", "authentication"),
            (HttpStatusCode.TooManyRequests, "sensitive server body", "rate limit"),
            (HttpStatusCode.ServiceUnavailable, "sensitive server body", "unavailable"),
            (HttpStatusCode.OK, "not JSON", "invalid transcript"),
            (HttpStatusCode.OK, """{"text":"  "}""", "No speech"),
            (HttpStatusCode.OK, """{"text":123}""", "invalid transcript") })
        {
            using var adapter = new GroqTranscriber("fixture-key", new FakeHandler((_, _) =>
                Task.FromResult(Reply(item.Item1, item.Item2))));
            var failure = await Expect<TranscriptionException>(() => adapter.TranscribeAsync(pcm));
            Check(failure.Message.Contains(item.Item3, StringComparison.OrdinalIgnoreCase) &&
                !failure.Message.Contains("sensitive server body") && !failure.Message.Contains("fixture-key"),
                "Safe error: " + item.Item3);
        }

        using var offline = new GroqTranscriber("fixture-key", new FakeHandler((_, _) =>
            throw new HttpRequestException("private connection details")));
        Check((await Expect<TranscriptionException>(() => offline.TranscribeAsync(pcm))).Message.Contains("Could not reach"),
            "Network error handled");
        using var timeout = new GroqTranscriber("fixture-key", new FakeHandler((_, _) =>
            throw new TaskCanceledException("simulated provider timeout")));
        Check((await Expect<TranscriptionException>(() => timeout.TranscribeAsync(pcm))).Message.Contains("timed out"),
            "Timeout distinguished from user cancellation");
        using var inflight = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var slow = new GroqTranscriber("fixture-key", new FakeHandler(async (_, token) =>
        {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return Reply(HttpStatusCode.OK, """{"text":"late"}""");
        }));
        var pending = slow.TranscribeAsync(pcm, inflight.Token);
        await entered.Task;
        inflight.Cancel();
        await Expect<OperationCanceledException>(() => pending);
        Check(pending.IsCanceled, "In-flight cancellation rejects late response");
        Console.WriteLine("Groq adapter fixture checks passed. No network request or microphone recording performed.");
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<T> Expect<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T ex) { return ex; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return send(request, cancellationToken);
        }
    }
}
