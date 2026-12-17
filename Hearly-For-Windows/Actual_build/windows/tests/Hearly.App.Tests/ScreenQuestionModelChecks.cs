using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Hearly.App;
using Hearly.Listen;

internal static class ScreenQuestionModelChecks
{
    internal static async Task RunAsync(bool live, string? credentialFile)
    {
        const string title = "Hearly model adapter marker fixture";
        using var editor = ScreenWindowChecks.LaunchEditor(title, false);
        try
        {
            ScreenWindowTarget? target = null;
            for (int attempt = 0; attempt < 100 && target is null; attempt++)
            {
                target = ScreenWindowChecks.FindFixture(title);
                if (target is null) await Task.Delay(100);
            }
            if (target is null) throw new InvalidOperationException("Editor fixture was unavailable.");
            if (live)
            {
                using var frame = await CaptureAsync(target);
                string? Key(string name) => ApiCredentials.Get(name) ??
                    (credentialFile is null ? null : ApiCredentials.ReadValue(credentialFile, name));
                string? key = Key("OPENAI_API_KEY");
                Require(!string.IsNullOrWhiteSpace(key), "Configured OpenAI API credentials are available");
                using var client = new HttpClient();
                var models = new ScreenQuestionModels(client, key);
                var answer = await models.AnswerAsync("Explain this screen. Quote the visible marker name and value.",
                    [new(frame, true)], [], [], CancellationToken.None);
                Require(answer?.Contains("hearlyScreenMarker", StringComparison.OrdinalIgnoreCase) == true &&
                    answer.Contains("712", StringComparison.Ordinal) && !frame.HasPixels,
                    "Configured provider identifies the silent editor's visible marker and releases its image");
                return;
            }

            Require(App.IsExplicitScreenQuestion("Explain this screen") &&
                App.IsExplicitScreenQuestion("Explain this app, please") &&
                !App.IsExplicitScreenQuestion("How does recursion work?"),
                "Screen intent distinguishes an explicit request from an ordinary question");
            Require(!new HearlySettings().AllowVisualUploads, "Image upload requires an opt-in");
            await VerifyArchivedImageAsync(target);

            using (var frame = await CaptureAsync(target))
            {
                var borrowed = frame.Pixels;
                var transcript = new TranscriptChunk(Guid.NewGuid(), frame.Target.Owner, frame.CapturedAt.AddSeconds(-5),
                    frame.CapturedAt, "The speaker introduced a marker.");
                using var handler = new TestHandler(frame, HttpStatusCode.OK, transcript: transcript);
                using var client = new HttpClient(handler);
                var models = new ScreenQuestionModels(client, "fixture");
                var answer = await models.AnswerAsync("Explain this screen", [new(frame, true)], [transcript], [], CancellationToken.None);
                Require(answer == "The editor defines hearlyScreenMarker as 712." &&
                    handler.SolCalls == 1 &&
                    !frame.HasPixels && !borrowed.Span.ContainsAnyExcept((byte)0),
                    "A screenshot and transcript produce one streamed answer and clear the image after success");
            }

            using (var frame = await CaptureAsync(target))
            {
                using var handler = new TestHandler(frame, HttpStatusCode.ServiceUnavailable);
                using var client = new HttpClient(handler);
                var models = new ScreenQuestionModels(client, "fixture");
                try
                {
                    await models.AnswerAsync("Explain this screen", [new(frame, true)], [], [], CancellationToken.None);
                    throw new InvalidOperationException("The simulated failure was not reported.");
                }
                catch (HttpRequestException)
                {
                    Require(!frame.HasPixels && handler.SolCalls == 1, "Provider failure clears the one-time image");
                }
            }

            using (var frame = await CaptureAsync(target))
            using (var cancellation = new CancellationTokenSource())
            using (var handler = new TestHandler(frame, HttpStatusCode.OK, hold: true))
            using (var client = new HttpClient(handler))
            {
                var models = new ScreenQuestionModels(client, "fixture");
                var request = models.AnswerAsync("Explain this screen", [new(frame, true)], [], [], cancellation.Token);
                await handler.Received.Task.WaitAsync(TimeSpan.FromSeconds(5));
                cancellation.Cancel();
                try
                {
                    await request;
                    throw new InvalidOperationException("The simulated cancellation was not reported.");
                }
                catch (OperationCanceledException)
                {
                    Require(!frame.HasPixels && handler.SolCalls == 1, "Cancellation clears the one-time image");
                }
            }

            using (var frame = await CaptureAsync(target))
            using (var handler = new TestHandler(frame, HttpStatusCode.OK, hold: true))
            using (var client = new HttpClient(handler))
            {
                var models = new ScreenQuestionModels(client, "fixture", TimeSpan.FromSeconds(1));
                try
                {
                    await models.AnswerAsync("Explain this screen", [new(frame, true)], [], [], CancellationToken.None);
                    throw new InvalidOperationException("The simulated timeout was not reported.");
                }
                catch (OperationCanceledException)
                {
                    Require(handler.SolCalls == 1 && !frame.HasPixels,
                        "Provider timeout clears the prepared image");
                }
            }

            using (var frame = await CaptureAsync(target))
            using (var handler = new TestHandler(frame, HttpStatusCode.OK))
            using (var client = new HttpClient(handler))
            {
                var models = new ScreenQuestionModels(client, "fixture");
                var answer = await models.AnswerAsync("Explain this screen", [], [], [], CancellationToken.None);
                Require(answer is null && handler.SolCalls == 0,
                    "With no permitted image or evidence, the adapter makes no request");
            }
        }
        finally
        {
            if (!editor.HasExited) editor.Kill();
        }
    }

    private static async Task VerifyArchivedImageAsync(ScreenWindowTarget target)
    {
        var directory = Directory.CreateTempSubdirectory("hearly-model-archive-");
        try
        {
            using var live = await CaptureAsync(target);
            var capturedAt = DateTimeOffset.UtcNow.AddHours(-23);
            using var original = new WindowFrame(target, live.Width, live.Height, capturedAt, live.Pixels.ToArray());
            var info = new AutomaticScreenObservation(original.Id, Guid.NewGuid(), target.Owner, target,
                original.Width, original.Height, capturedAt, ScreenCaptureReason.SourceStart, TimeSpan.Zero);
            using (var history = new AutomaticScreenHistory(() => capturedAt, 64L * 1024 * 1024))
            {
                history.EnableArchive(directory.FullName);
                Require(history.Keep(info, original), "Archived the historical provider fixture");
            }
            using var reopened = new AutomaticScreenHistory(() => DateTimeOffset.UtcNow, 64L * 1024 * 1024);
            reopened.EnableArchive(directory.FullName);
            using var restored = reopened.Copy(info.FrameId) ?? throw new InvalidOperationException("Historical image unavailable.");
            Require(restored.Pixels.Span.SequenceEqual(live.Pixels.Span), "Historical request uses the exact retained pixels");
            using var handler = new TestHandler(restored, HttpStatusCode.OK, historical: true);
            using var client = new HttpClient(handler);
            var models = new ScreenQuestionModels(client, "fixture");
            await models.AnswerAsync("Explain the screen 23 hours ago", [new(restored, false)], [], [], CancellationToken.None);
            Require(handler.SolCalls == 1 && !restored.HasPixels,
                "The 23-hour-old archive frame reached Sol with its historical ID and the staged copy cleared");
        }
        finally { directory.Delete(recursive: true); }
    }

    private static async Task<WindowFrame> CaptureAsync(ScreenWindowTarget target) =>
        await WindowsGraphicsWindowCapture.CaptureAsync(target) ??
            throw new InvalidOperationException("No editor image was available for the model fixture.");

    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }

    private sealed class TestHandler(WindowFrame frame, HttpStatusCode status, bool hold = false,
        bool historical = false, TranscriptChunk? transcript = null) : HttpMessageHandler
    {
        internal int SolCalls;
        internal readonly TaskCompletionSource Received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string SourceId => (historical ? "k_" : "r_") + frame.Id.ToString("N");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            SolCalls++;
            Require(request.RequestUri?.AbsoluteUri == "https://api.openai.com/v1/responses",
                "The request goes directly to the OpenAI Responses endpoint");
            using var body = await request.Content!.ReadAsStreamAsync(cancellation);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancellation);
            var root = json.RootElement;
            Require(root.GetProperty("model").GetString() == "gpt-6-sol" &&
                root.GetProperty("reasoning").GetProperty("effort").GetString() == "low" &&
                root.GetProperty("stream").GetBoolean() && !root.GetProperty("store").GetBoolean(),
                "Direct Sol uses low effort and a streaming request with storage disabled");
            var parts = root.GetProperty("input")[0].GetProperty("content");
            Require(parts.GetArrayLength() == 3 && parts[0].GetProperty("type").GetString() == "input_text" &&
                parts[1].GetProperty("text").GetString()!.Contains(SourceId) &&
                parts[2].GetProperty("type").GetString() == "input_image", "Sol receives the question and the selected image with its source ID");
            using var evidence = JsonDocument.Parse(parts[0].GetProperty("text").GetString()!);
            var supplied = evidence.RootElement.GetProperty("transcript");
            Require(transcript is null ? supplied.GetArrayLength() == 0 :
                supplied.GetArrayLength() == 1 && supplied[0].GetProperty("text").GetString() == transcript.Text,
                "The same Sol request carries the selected transcript alongside the image");
            var url = parts[2].GetProperty("image_url").GetString()!;
            const string header = "data:image/png;base64,";
            Require(url.StartsWith(header, StringComparison.Ordinal), "Sol receives a PNG image data URL");
            var bytes = Convert.FromBase64String(url[header.Length..]);
            try
            {
                using var png = new MemoryStream(bytes);
                var decoded = new PngBitmapDecoder(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                Require(decoded.PixelWidth == frame.Width && decoded.PixelHeight == frame.Height,
                    "The adapter image decodes to the captured dimensions");
            }
            finally { Array.Clear(bytes); }
            Received.TrySetResult();
            if (hold) await Task.Delay(Timeout.Infinite, cancellation);
            if (status != HttpStatusCode.OK) return new HttpResponseMessage(status);
            var events = new[]
            {
                new { type = "response.output_text.delta", delta = "The editor defines " },
                new { type = "response.output_text.delta", delta = "hearlyScreenMarker as 712." },
                new { type = "response.completed", delta = "" }
            };
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(string.Concat(events.Select(item => "data: " +
                    JsonSerializer.Serialize(item) + "\n\n")), Encoding.UTF8, "text/event-stream")
            };
        }
    }
}
