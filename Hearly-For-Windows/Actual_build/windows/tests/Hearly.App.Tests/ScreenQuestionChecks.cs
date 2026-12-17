using System.Net;
using System.Net.Http;
using System.Text.Json;
using Hearly.App;
using Hearly.Listen;

internal static class ScreenQuestionChecks
{
    internal static async Task RunAsync()
    {
        var time = DateTimeOffset.UtcNow;
        var target = new ScreenWindowTarget(42, new AudioSource(5, time.UtcDateTime, "Editor"),
            1, "Editor", new CaptureApp("editor", "Editor"));
        WindowFrame Frame() => new(target, 2, 2, time, Enumerable.Repeat((byte)123, 16).ToArray());
        using var frame = Frame();
        var pixels = frame.Pixels;
        int captures = 0;
        Task<WindowFrame?> Capture(CancellationToken _)
        {
            captures++;
            return Task.FromResult<WindowFrame?>(frame);
        }
        using var stub = new ImageStub();
        using var client = new HttpClient(stub);
        var provider = new GeminiScreenProvider(client, "gemini-test", "fixture-key");

        Require(await ScreenQuestion.AnswerAsync("Explain this screen", false, Capture, provider.AnswerAsync, default)
            is null && captures == 0 && stub.Requests == 0, "Upload disabled avoids capture and provider requests");
        Require(await ScreenQuestion.AnswerAsync("Catch me up on the lecture", true, Capture, provider.AnswerAsync, default)
            is null && captures == 0 && stub.Requests == 0, "A catch-up question does not take a fresh screenshot");
        Require(!ScreenQuestion.NeedsCurrentScreen("Do not explain this screen") &&
            !ScreenQuestion.NeedsCurrentScreen("Explain this screen from five minutes ago"),
            "Negated and historical language do not request a new image");
        var reply = await ScreenQuestion.AnswerAsync("Explain this screen", true, Capture, provider.AnswerAsync, default);
        Require(reply == "EDITOR-MARKER-42" && captures == 1 && stub.Requests == 1,
            "A screen-only question sends one image and returns the provider answer");
        Require(!frame.HasPixels && !pixels.Span.ContainsAnyExcept((byte)0), "Success clears the request pixels");

        using var failed = Frame();
        try
        {
            await ScreenQuestion.AnswerAsync("Explain this window", true, _ => Task.FromResult<WindowFrame?>(failed),
                (_, _, _) => Task.FromException<string>(new HttpRequestException("Fixture failure")), default);
            throw new InvalidOperationException("Expected provider failure.");
        }
        catch (HttpRequestException) { }
        Require(!failed.HasPixels, "Provider failure clears the request pixels");

        using var canceled = Frame();
        using var cancel = new CancellationTokenSource();
        try
        {
            await ScreenQuestion.AnswerAsync("Explain this app", true, _ => Task.FromResult<WindowFrame?>(canceled),
                (_, _, token) => { cancel.Cancel(); return Task.FromCanceled<string>(token); }, cancel.Token);
            throw new InvalidOperationException("Expected cancellation.");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        Require(!canceled.HasPixels, "Cancellation clears the request pixels");
    }

    internal static async Task VerifyLiveRequestAsync(App app, QuestionContext editor, CancellationToken token)
    {
        using var stub = new ImageStub();
        using var client = new HttpClient(stub);
        var provider = new GeminiScreenProvider(client, "gemini-test", "fixture-key");
        int captures = 0;
        WindowFrame? observed = null;
        var answer = await ScreenQuestion.AnswerAsync("Explain this screen", true, async cancellation =>
        {
            captures++;
            observed = await app.CaptureExplicitScreenAsync(editor, cancellation);
            Require(observed?.Target == editor.ScreenTarget && observed is not null,
                "The model request captures the saved silent editor HWND");
            return observed;
        }, provider.AnswerAsync, token);
        Require(answer == "EDITOR-MARKER-42" && captures == 1 && stub.Requests == 1 && observed?.HasPixels == false,
            "Live one-shot screen image is sent once to the stub and cleared after the request");
    }

    private static void Require(bool pass, string label)
    {
        if (!pass) throw new InvalidOperationException($"FAIL: {label}");
        Console.WriteLine($"PASS: {label}");
    }

    private sealed class ImageStub : HttpMessageHandler
    {
        internal int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            using var json = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(token));
            var parts = json.RootElement.GetProperty("contents")[0].GetProperty("parts");
            var image = parts[1].GetProperty("inline_data");
            Require(request.RequestUri?.Host == "generativelanguage.googleapis.com" && parts.GetArrayLength() == 2 &&
                parts[0].GetProperty("text").GetString()!.Contains("Explain this screen") &&
                image.GetProperty("mime_type").GetString() == "image/jpeg" &&
                image.GetProperty("data").GetBytesFromBase64().AsSpan().StartsWith(new byte[] { 255, 216 }),
                "The configured Gemini adapter sends exactly one JPEG with the question");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"candidates":[{"content":{"parts":[{"text":"EDITOR-MARKER-42"}]}}]}""")
            };
        }
    }
}

