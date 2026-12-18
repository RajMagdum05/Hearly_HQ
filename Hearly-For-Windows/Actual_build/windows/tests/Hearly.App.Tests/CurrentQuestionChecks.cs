using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Hearly.App;
using Hearly.Listen;
using Hearly.Retrieval;

internal static class CurrentQuestionChecks
{
    private const string CppQuestion = "I am not understanding what he is teaching. Explain it to me simply.";

    internal static async Task RunAsync(string fixture)
    {
        var app = new App();
        var directory = Path.Combine(Path.GetTempPath(), $"hearly-m1-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            await CheckCppAsync(fixture, directory);
            await CheckNativeAsync(app, directory);
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }
    }

    private static async Task CheckCppAsync(string fixture, string directory)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixture, "transcript.json")));
        var store = new LocalTranscriptStore(directory);
        var cutoff = DateTimeOffset.UtcNow.AddSeconds(-1);
        var source = new CurrentQuestionSource("fixture-cpp-player", Guid.NewGuid());
        var owner = new AudioSource(1, cutoff.UtcDateTime.AddMinutes(-5), "CPP fixture");
        TranscriptChunk Row(Guid id, double start, double end, string text, CurrentQuestionSource scope) =>
            new(id, owner, cutoff.AddSeconds(start - 121), cutoff.AddSeconds(end - 121), text)
            { CaptureAppId = scope.AppId, CaptureSessionId = scope.SessionId!.Value };
        var expected = json.RootElement.GetProperty("segments").EnumerateArray().Select((item, i) =>
            Row(Guid.Parse($"00000000-0000-0000-0000-{i + 1:000000000000}"), item.GetProperty("start").GetDouble(),
                item.GetProperty("end").GetDouble(), item.GetProperty("text").GetString()!, source)).ToArray();
        foreach (var row in expected) Require(store.Save(row), "C++ transcript fixture stored");
        foreach (var row in new[]
        {
            Row(Guid.NewGuid(), 112, 114, "Wrong session", source with { SessionId = Guid.NewGuid() }),
            Row(Guid.NewGuid(), 112, 114, "Wrong app", source with { AppId = "unrelated" }),
            Row(Guid.NewGuid(), 119.5, 121.5, "Crosses the question cutoff", source),
            Row(Guid.NewGuid(), 121.5, 121.75, "After the question cutoff", source),
            Row(Guid.NewGuid(), 54, 65, "Starts beyond the allowed overlap", source),
            Row(Guid.NewGuid(), 58, 61, "Ends at the start of the window", source),
            expected[2] with { Id = Guid.NewGuid(), EndUtc = expected[2].EndUtc.AddMilliseconds(-1) }
        }) Require(store.Save(row), "Distractor stored");

        Require(CurrentQuestionEvidence.Route(CppQuestion, false, true) == EvidencePath.ScreenshotAndTranscript &&
            CurrentQuestionEvidence.Route("What did the lecturer say about headers?", false, true) == EvidencePath.TranscriptOnly &&
            CurrentQuestionEvidence.Route("What did he say without a screenshot?", false, true) == EvidencePath.TranscriptOnly &&
            CurrentQuestionEvidence.Route("What is a pointer?", false, true) is null &&
            CurrentQuestionEvidence.Route("What did he say earlier?", false, true) is null,
            "Exact C++ wording is current with a frame; transcript-only, general and historical routes preserved");

        var now = DateTimeOffset.UtcNow;
        var reopened = new LocalTranscriptStore(directory);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var began = Stopwatch.GetTimestamp();
            var rows = reopened.ReadRecent();
            var transcript = CurrentQuestionEvidence.SelectTranscript(source, cutoff, now, rows, cutoff, false);
            Require(transcript.Spans.SequenceEqual(expected) && transcript.State == "stale" && transcript.Reason == "coverage_gap",
                "C++ retained the expected 15 exact transcript spans, excluding wrong source and unsafe boundary rows");
            var png = File.ReadAllBytes(Path.Combine(fixture, "pause-02-01.png"));
            var bits = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            Require(bits.PixelWidth == 1920 && bits.PixelHeight == 1080, "Exact 02:01 fixture dimensions");
            using var frame = new WindowFrame(new ScreenWindowTarget(0, owner, 0, "", new(source.AppId, "Fixture")),
                bits.PixelWidth, bits.PixelHeight, cutoff, [1], Guid.Parse("00000000-0000-0000-0000-000000000121"));
            using var image = new ScreenModelImage(frame, true, png);
            var bundle = new CurrentQuestionEvidence(Guid.NewGuid(), CppQuestion, cutoff, source, transcript, new("available", null, image));
            await CheckPayloadAsync(bundle, Stopwatch.GetElapsedTime(began), attempt == 0 ? "C++ cold store" : "C++ warm store");
        }

        var edge = Row(Guid.NewGuid(), 57, 62, "Start-crossing span", source);
        var repeated = expected[2] with { Id = Guid.NewGuid(), StartUtc = cutoff.AddSeconds(-10), EndUtc = cutoff.AddSeconds(-9) };
        var selected = CurrentQuestionEvidence.SelectTranscript(source, cutoff, now, expected.Append(edge).Append(repeated), null, true);
        Require(selected.State == "stale" && selected.Reason == "asr_pending" && selected.ProcessedThrough is null &&
            selected.Spans.Length == 17 && selected.Spans[0] == edge && selected.Spans.Contains(repeated),
            "Bounded earlier overlap and a distinct repetition retained, pending ASR explicit");
        var longRow = expected[^1] with { Text = new string('x', 16 * 1024 + 1) };
        Require(CurrentQuestionEvidence.SelectTranscript(source, cutoff, now, [longRow], null, false).Reason == "coverage_gap" &&
            CurrentQuestionEvidence.SelectTranscript(source, cutoff, now, [], null, false).Reason == "no_speech" &&
            CurrentQuestionEvidence.SelectTranscript(source, cutoff, now, expected, null, false, blocked: true).Reason == "blocked" &&
            CurrentQuestionEvidence.SelectTranscript(source, cutoff, now, expected, null, false, ambiguous: true).State == "ambiguous" &&
            CurrentQuestionEvidence.SelectTranscript(source, cutoff, now.AddHours(49), expected, null, false).Reason == "expired",
            "Size, silent, blocked, ambiguous and expired transcript states");
        var noImage = new CurrentQuestionEvidence(Guid.NewGuid(), CppQuestion, cutoff, source, selected, new("unavailable", "blocked"));
        await CheckPayloadAsync(noImage, null, "C++ transcript with blocked image");
        Console.WriteLine("PASS 02:01 evidence: t_cpp01 through t_cpp15 and r_cpp0201; original ASR words preserved");
    }

    private static async Task CheckNativeAsync(App app, string directory)
    {
        const string title = "Hearly M1 native window fixture";
        using var editor = ScreenWindowChecks.LaunchEditor(title, false);
        ScreenWindowTarget? target = null;
        try
        {
            for (int i = 0; i < 100 && target is null; i++)
            {
                target = ScreenWindowChecks.FindFixture(title);
                if (target is null) await Task.Delay(100);
            }
            if (target is null) throw new InvalidOperationException("Native M1 fixture window did not open.");
            var cutoff = DateTimeOffset.UtcNow;
            var context = new QuestionContext(target.Handle, target.Owner.ProcessId, target.App.DisplayName, title, cutoff)
                { ScreenTarget = target };
            var session = Guid.NewGuid();
            var source = new CurrentQuestionSource(target.App.Id, session);
            var row = new TranscriptChunk(Guid.NewGuid(), target.Owner, cutoff.AddSeconds(-15), cutoff.AddSeconds(-10),
                "Sample transcript persisted for the native capture check.")
                { CaptureAppId = target.App.Id, CaptureSessionId = session };
            Require(new LocalTranscriptStore(directory).Save(row), "Native check row saved to the real transcript store");
            var store = new LocalTranscriptStore(directory);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var began = Stopwatch.GetTimestamp();
                var speech = CurrentQuestionEvidence.SelectTranscript(source, cutoff, DateTimeOffset.UtcNow,
                    store.ReadRecent(), null, false);
                var screen = await app.ReadCurrentScreenshotAsync(context, target.ReadBrowserCaption(), target.Owner, () => true, CancellationToken.None);
                using var image = screen.Image ?? throw new InvalidOperationException($"Native capture failed: {screen.State}/{screen.Reason}");
                var pixels = image.Frame.Pixels.ToArray();
                bool color = false;
                for (int i = 0; i + 2 < pixels.Length; i += 4)
                    if (pixels[i] == 205 && pixels[i + 1] == 250 && pixels[i + 2] == 255) { color = true; break; }
                Require(color && image.Frame.Target == target && speech.Spans.SequenceEqual([row]),
                    "Windows Graphics Capture returned the expected live editor pixels, with the correct persisted transcript");
                var bundle = new CurrentQuestionEvidence(Guid.NewGuid(), "Explain this screen.", cutoff, source, speech, screen);
                await CheckPayloadAsync(bundle, Stopwatch.GetElapsedTime(began), attempt == 0 ? "Native cold store/capture" : "Native warm repeat");
            }

            var blocked = await app.ReadCurrentScreenshotAsync(context, null, null, () => false, CancellationToken.None);
            Require(blocked is { Reason: "blocked", Image: null }, "Blocked current frame contains no image");
            int validations = 0;
            var switched = await app.ReadCurrentScreenshotAsync(context, null, null, () => true, CancellationToken.None,
                () => ++validations < 3);
            Require(switched is { State: "stale", Reason: "target_changed", Image: null },
                "Pixels acquired before observing a source switch are discarded");
            var silent = CurrentQuestionEvidence.SelectTranscript(source with { SessionId = null }, cutoff, cutoff, [], null, false);
            var screenOnly = await app.ReadCurrentScreenshotAsync(context, null, null, () => true, CancellationToken.None);
            Require(screenOnly.Image is not null && silent.Spans.Length == 0, "Approved live frame can exist without a speech session");
            await CheckPayloadAsync(new(Guid.NewGuid(), "Explain this screen.", cutoff, source with { SessionId = null }, silent, screenOnly),
                null, "Native screen with no transcript");
            editor.Kill();
            await editor.WaitForExitAsync();
            var stale = await app.ReadCurrentScreenshotAsync(context, null, null, () => true, CancellationToken.None);
            Require(stale is { State: "stale", Reason: "target_changed", Image: null }, "Closed target cannot contribute pixels");
            Console.WriteLine("PASS native capture and store handoff (real Windows pixels; seeded store row)");
        }
        finally
        {
            if (!editor.HasExited) { editor.Kill(); await editor.WaitForExitAsync(); }
        }
    }

    private static async Task CheckPayloadAsync(CurrentQuestionEvidence bundle, TimeSpan? preparation, string label)
    {
        using var handler = new PayloadHandler();
        using var http = new HttpClient(handler);
        var models = new ScreenQuestionModels(http, "in-process-fixture");
        var image = bundle.Screenshot.Image;
        int imageBytes = image?.PreparedPng?.Length ?? 0;
        await models.AnswerAsync(bundle.Question, image is null ? [] : [image], bundle.Transcript.Spans, [],
            CancellationToken.None, currentEvidence: bundle);
        using var payload = JsonDocument.Parse(handler.Body);
        var content = payload.RootElement.GetProperty("input")[0].GetProperty("content");
        using var input = JsonDocument.Parse(content[0].GetProperty("text").GetString()!);
        var evidence = input.RootElement.GetProperty("currentEvidence");
        var sent = input.RootElement.GetProperty("transcript").EnumerateArray().ToArray();
        Require(evidence.GetProperty("requestId").GetGuid() == bundle.RequestId &&
            evidence.GetProperty("cutoffMs").GetInt64() == bundle.Cutoff.ToUnixTimeMilliseconds() &&
            evidence.GetProperty("screenshot").GetProperty("state").GetString() == bundle.Screenshot.State &&
            sent.Select(span => span.GetProperty("sourceId").GetString()).SequenceEqual(bundle.Transcript.Spans.Select(row => $"t_{row.Id:N}")) &&
            sent.Select(span => span.GetProperty("text").GetString()).SequenceEqual(bundle.Transcript.Spans.Select(row => row.Text)),
            "Actual provider adapter serialized the same request, cutoff, screenshot state, transcript IDs and unmodified ASR");
        Require(content.GetArrayLength() == (image is null ? 1 : 3) && (image is null ||
            evidence.GetProperty("screenshot").GetProperty("frame").GetProperty("id").GetString() == image.SourceId &&
            Convert.FromBase64String(content[2].GetProperty("image_url").GetString()!["data:image/png;base64,".Length..]).Length == imageBytes),
            "Payload carries the correct current frame ID and encoded size");
        Require(image is null || !image.Frame.HasPixels && image.PreparedPng!.All(value => value == 0), "App releases current pixels and encoded image");
        int transcriptBytes = bundle.Transcript.Spans.Sum(row => Encoding.UTF8.GetByteCount(row.Text));
        Console.WriteLine($"{label}: prepMs={preparation?.TotalMilliseconds:F2}, transcriptBytes={transcriptBytes}, imageBytes={imageBytes}, requestBytes={handler.Body.Length}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class PayloadHandler : HttpMessageHandler
    {
        internal byte[] Body { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            return new(HttpStatusCode.OK) { Content = new StringContent("data: {\"type\":\"response.completed\"}\n\n") };
        }
    }
}
