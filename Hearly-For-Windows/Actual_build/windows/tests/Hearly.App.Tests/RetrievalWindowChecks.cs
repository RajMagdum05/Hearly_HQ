using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Hearly.App;
using Hearly.Listen;

internal static class RetrievalWindowChecks
{
    // Exercise the production submit method and dispatcher without starting desktop capture.
    private sealed class IsolatedApp(ScreenQuestionModels models, LocalTranscriptStore store, CapturePermissions permissions)
        : App(models, store, permissions)
    {
        protected override void OnStartup(StartupEventArgs e) { }
    }

    internal static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("hearly-question-submit-");
        try
        {
            var store = new LocalTranscriptStore(dir.FullName);
            var permissions = new CapturePermissions(Path.Combine(dir.FullName, "permissions.json"));
            var app = new CaptureApp(@"exe:C:\fixture\lecture.exe", "Lecture");
            if (!permissions.Set(app, CapturePermission.Allowed, out var error)) throw new IOException(error);
            var now = DateTimeOffset.UtcNow;
            var row = new TranscriptChunk(Guid.NewGuid(), new AudioSource(1, now.UtcDateTime, "Lecture"),
                now.AddSeconds(-15), now.AddSeconds(-10), "Magma cools underground to form intrusive igneous rock.")
                { CaptureAppId = app.Id, CaptureSessionId = Guid.NewGuid() };
            if (!store.Save(row)) throw new InvalidOperationException("Fixture write failed.");
            using var handler = new Handler();
            using var http = new HttpClient(handler);
            var desktop = new IsolatedApp(new ScreenQuestionModels(http, "fixture"), store, permissions);
            var context = new DispatcherSynchronizationContext(desktop.Dispatcher);
            SynchronizationContext.SetSynchronizationContext(context);
            var question = "Why did the lecturer say magma cools underground?";
            desktop.SubmitTypedQuestion(question);
            Wait(desktop, handler, 1);
            using var grounded = JsonDocument.Parse(handler.Packets[0]);
            var root = grounded.RootElement;
            if (root.GetProperty("question").GetString() != question ||
                root.GetProperty("transcript")[0].GetProperty("session").GetGuid() != row.CaptureSessionId ||
                root.GetProperty("transcript")[0].GetProperty("text").GetString() != row.Text)
                throw new InvalidOperationException("Unexpected lecture payload.");
            desktop.SubmitTypedQuestion("Explain compound interest.");
            Wait(desktop, handler, 2);
            using var general = JsonDocument.Parse(handler.Packets[1]);
            if (general.RootElement.GetProperty("mode").GetString() != "general" ||
                general.RootElement.GetProperty("transcript").GetArrayLength() != 0)
                throw new InvalidOperationException("General question received capture content.");
            Console.WriteLine("PASS Windows typed submission -> captured lecture -> teacher request");
            Console.WriteLine("PASS Windows typed submission -> general question -> teacher request without capture");
        }
        finally
        {
            foreach (var file in dir.EnumerateFiles()) file.Delete();
            dir.Delete();
        }
    }

    private static void Wait(App app, Handler handler, int count)
    {
        var frame = new DispatcherFrame();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle, app.Dispatcher) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (handler.Packets.Count >= count || DateTime.UtcNow >= deadline) frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        if (handler.Packets.Count != count) throw new TimeoutException("Expected one teacher request per submission.");
    }

    private sealed class Handler : HttpMessageHandler
    {
        internal List<string> Packets { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellation));
            var root = json.RootElement;
            var content = root.GetProperty("input")[0].GetProperty("content");
            if (request.RequestUri?.AbsoluteUri != "https://api.openai.com/v1/responses" ||
                root.GetProperty("model").GetString() != "gpt-6-sol" || content.GetArrayLength() != 1)
                throw new InvalidOperationException("Expected a text-only request to Sol.");
            Packets.Add(content[0].GetProperty("text").GetString()!);
            return new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("data: {\"type\":\"response.output_text.delta\",\"delta\":\"Fixture answer.\"}\n\n" +
                    "data: {\"type\":\"response.completed\"}\n\n", null, "text/event-stream") };
        }
    }
}
