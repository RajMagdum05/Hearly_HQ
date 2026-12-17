using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hearly.App;
using Hearly.Listen;
using Hearly.Retrieval;

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
var capturePath = Path.Combine(root, "Local", "Hearly_Testing",
    "ChromeRoutingQuality", "Deck-f759bf3be2d244ca9accee0c7e3c1eaf", "Hearly-Capture-Policy-Acceptance");
if (args.Length > 0)
{
    if (args is ["--semantic-benchmark"])
    {
        BenchmarkSemantic();
        return 0;
    }
    if (args.Length is not (5 or 6) || args[0] != "--query" ||
        !Guid.TryParse(args[2], out var session) || !DateTimeOffset.TryParse(args[3], CultureInfo.InvariantCulture, out var askedAt) ||
        args.Length == 6 && args[5] != "--pair")
    {
        Console.Error.WriteLine("Usage: --query <capture directory> <session GUID> <question time with offset> <question> [--pair]");
        return 2;
    }
    QueryCapture(Path.GetFullPath(args[1]), session, askedAt, args[4], args.Length == 6);
    return 0;
}
ReplayCapture(capturePath);
RunScenarios();
await HandoffChecks.Run();
return 0;

static void QueryCapture(string path, Guid session, DateTimeOffset askedAt, string question, bool pair)
{
    ReadCapture(path, askedAt, (transcript, ocr, frames, _) =>
    {
        var apps = transcript.Where(row => row.CaptureSessionId == session && row.EndUtc <= askedAt)
            .Select(row => row.CaptureAppId).Concat(frames.Where(row => row.CaptureSessionId == session)
                .Select(row => row.Target.App.Id)).Where(app => app is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (apps.Length != 1) throw new InvalidDataException("The supplied session must identify one app in this capture.");
        var request = new RetrievalRequest(question, askedAt, session, apps[0], pair ? FrameSelection.BeforeAfter : QuestionRetrieval.Selection(question));
        var result = Retriever.Find(request, transcript, ocr, frames);
        var options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            result.Question, result.Path, result.SessionId, result.SpeechStatus, result.VisualStatus,
            Transcript = result.Transcript.Select(row => new { row.Id, row.StartUtc, row.EndUtc, row.Text }),
            Frames = result.Frames.Select(row => new { row.FrameId, row.CapturedAt })
        }, options));
    });
}

static void ReplayCapture(string path)
{
    var askedAt = DateTimeOffset.Parse("2026-12-13T19:28:30+05:30");
    var session = Guid.Parse("de3de031-d210-4c61-a169-beb85c5b1340");
    var expectedSpeech = Guid.Parse("9913be80-b42a-4431-bf82-8b3994f315be");
    var expectedFrame = Guid.Parse("57010beb-cbd7-45e2-849f-23606560f851");
    const string question = "Why did he mark a vertex as visited when it enters the queue on that slide?";

    ReadCapture(path, askedAt, (availableSpeech, availableOcr, frames, history) =>
    {
        var app = availableSpeech.Single(row => row.Id == expectedSpeech).CaptureAppId!;
        var captureRequest = new RetrievalRequest(question, askedAt, session, app);
        var current = frames.Last();
        Console.WriteLine($"CAPTURE CURRENT frame={current.FrameId} expected={current.FrameId == expectedFrame}");
        var recent = askedAt.AddSeconds(-20);
        var shortWindow = ScreenEvidenceFinder.Find(question, askedAt,
            availableSpeech.Where(row => row.StartUtc >= recent).ToArray(),
            availableOcr.Where(row => row.CapturedAt >= recent).ToArray(),
            frames.Where(row => row.CapturedAt >= recent).ToArray(), id => id == app);
        Report("CAPTURE RECENT", shortWindow.Transcript, shortWindow.Frames.Select(frame => frame.Observation), expectedSpeech, expectedFrame);
        var baseline = ScreenEvidenceFinder.Find(question, askedAt, availableSpeech, availableOcr, frames, id => id == app);
        Report("CAPTURE EXISTING", baseline.Transcript, baseline.Frames.Select(frame => frame.Observation), expectedSpeech, expectedFrame);
        var replay = Retriever.Find(captureRequest, availableSpeech, availableOcr, frames);
        Report("CAPTURE SELECTOR", replay.Transcript, replay.Frames, expectedSpeech, expectedFrame);
        Require(replay.Transcript.Any(row => row.Id == expectedSpeech) && replay.Frames.SingleOrDefault()?.FrameId == expectedFrame,
            "real captured lecture recovers the labeled passage and slide");
        const string transition = "What changed from Visited set to Recover the path?";
        var pair = QuestionRetrieval.Select(transition, askedAt, session, app, new HashSet<string> { app },
            availableSpeech, availableOcr, frames);
        var recovered = pair.Sources.Frames.Select(hit => hit.Observation.FrameId).ToArray();
        Require(recovered.SequenceEqual(new[] { expectedFrame, Guid.Parse("ef4a1f47-e4c9-4985-b38c-cb08a462451e") }),
            "live selector retrieves both labeled archived slides in transition order");
        var modelImages = new List<ScreenModelImage>();
        foreach (var frameId in recovered)
        {
            using var pixels = history.Copy(frameId);
            Require(pixels?.HasPixels == true, "selected slide has readable archived pixels");
            // Rebase the fixture clock for the provider adapter's wall-clock expiry check.
            modelImages.Add(new(new WindowFrame(pixels!.Target, pixels.Width, pixels.Height, DateTimeOffset.UtcNow,
                pixels.Pixels.ToArray(), frameId), false));
        }
        try { HandoffChecks.VerifyImages(modelImages, pair.Sources.Transcript).GetAwaiter().GetResult(); }
        finally { foreach (var image in modelImages) image.Frame.Dispose(); }
        var largerHistory = Enumerable.Range(0, 40).SelectMany(index => availableSpeech.Select(row => row with
        {
            CaptureSessionId = new Guid(index + 100, 0, 0, new byte[8]),
            StartUtc = row.StartUtc.AddMinutes(-index), EndUtc = row.EndUtc.AddMinutes(-index)
        })).Concat(availableSpeech).ToArray();
        Measure("selector / captured lecture", () => { _ = Retriever.Find(captureRequest, availableSpeech, availableOcr, frames); });
        Measure($"selector / {largerHistory.Length} passages", () => { _ = Retriever.Find(captureRequest, largerHistory, availableOcr, frames); });
        Measure("archive / labeled pixels", () =>
        {
            using var frame = history.Copy(expectedFrame);
            if (frame is null || frame.Pixels.Length == 0) throw new InvalidDataException("Labeled screenshot pixels unavailable.");
        }, 20);
    });
}

static void ReadCapture(string path, DateTimeOffset askedAt,
    Action<TranscriptChunk[], ScreenTextRecord[], AutomaticScreenObservation[], AutomaticScreenHistory> use)
{
    var transcript = ReadRows<TranscriptChunk>(Path.Combine(path, "Transcripts"));
    var ocr = ReadRows<ScreenTextRecord>(Path.Combine(path, "ScreenText"));
    // The archive can purge files on open, so use a disposable copy.
    var scratch = Directory.CreateTempSubdirectory("hearly-retrieval-");
    try
    {
        foreach (var file in CaptureFiles(Path.Combine(path, "ScreenFrames"), "*.frame"))
            File.Copy(file, Path.Combine(scratch.FullName, Path.GetFileName(file)));
        using var history = new AutomaticScreenHistory(() => askedAt, 64 * 1024 * 1024);
        history.EnableArchive(scratch.FullName, long.MaxValue);
        use(transcript.Where(row => row.EndUtc <= askedAt).ToArray(), ocr.Where(row => row.CapturedAt <= askedAt).ToArray(),
            history.Read().Where(row => row.CapturedAt <= askedAt).ToArray(), history);
    }
    finally
    {
        foreach (var file in scratch.EnumerateFiles()) file.Delete();
        scratch.Delete();
    }
}

static IEnumerable<string> CaptureFiles(string directory, string pattern) =>
    Directory.Exists(directory) ? Directory.EnumerateFiles(directory, pattern) : [];

static T[] ReadRows<T>(string directory) => CaptureFiles(directory, "*.json")
    .Where(path => Guid.TryParseExact(Path.GetFileNameWithoutExtension(path).Split('-', 2).Last(), "N", out _))
    .Select(path => JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? throw new InvalidDataException(path)).ToArray();

static void RunScenarios()
{
    var origin = DateTimeOffset.Parse("2026-12-13T10:00:00+05:30");
    var lecture = Id(1);
    var wrongLecture = Id(2);
    var meeting = Id(3);
    var source = new AudioSource(42, origin.UtcDateTime, "Replay");
    var target = new ScreenWindowTarget(0, source, 0, "Replay", new CaptureApp("fixture", "Fixture"));
    TranscriptChunk Speech(int number, Guid session, int start, int end, string text) =>
        new(Id(number), source, origin.AddSeconds(start), origin.AddSeconds(end), text)
        { CaptureSessionId = session, CaptureAppId = target.App.Id };
    AutomaticScreenObservation Frame(int number, int second) =>
        new(Id(number), lecture, source, target, 100, 100, origin.AddSeconds(second), ScreenCaptureReason.Periodic, TimeSpan.Zero);
    var passages = new[]
    {
        Speech(11, lecture, 35, 38, "Here is the first window in the array."),
        Speech(12, lecture, 40, 42, "Subtract two because the first value leaves the window."),
        Speech(13, lecture, 51, 53, "The second approach is faster because it removes repeated work."),
        Speech(14, wrongLecture, 40, 42, "Subtract two from both sides of the equation."),
        Speech(16, lecture, 47, 49, "In this different example the window size is two."),
        Speech(31, meeting, 240, 245, "Let's aim for Friday."),
        Speech(32, meeting, 1080, 1085, "QA needs more time."),
        Speech(33, meeting, 1380, 1385, "Okay, Monday if QA signs off. Priya will confirm.")
    };
    var frames = new[] { Frame(101, 30), Frame(102, 35), Frame(103, 39), Frame(104, 41),
        Frame(105, 42), Frame(106, 44), Frame(107, 49) };
    var pair = new RetrievalRequest("Why did he subtract 2?", origin.AddSeconds(55), lecture, target.App.Id, FrameSelection.BeforeAfter);
    var result = Retriever.Find(pair, passages, [], frames);
    Require(result.Path == EvidencePath.ScreenshotAndTranscript && result.Transcript.Any(row => row.Id == Id(12)) &&
        result.Transcript.All(row => row.CaptureSessionId == lecture), "lecture passage stays in scope");
    Require(result.Frames.Select(frame => frame.FrameId).SequenceEqual(new[] { Id(103), Id(105) }) &&
        result.VisualStatus == EvidenceStatus.Candidate, "seven-frame fixture selects labeled pair with OCR absent");
    var textOnly = Retriever.Find(pair with { Question = "Why did he say the second approach is faster?", Frames = FrameSelection.Single }, passages, [], frames);
    Require(textOnly.Path == EvidencePath.TranscriptOnly && textOnly.Transcript.Any(row => row.Id == Id(13)) &&
        textOnly.Frames.Count == 0, "spoken explanation uses transcript only");
    var standalone = Retriever.Find(pair with { Question = "Teach me sliding window with a simple example.", Frames = FrameSelection.Single }, passages, [], frames);
    Require(standalone.Path == EvidencePath.QuestionOnly && standalone.Transcript.Count == 0, "standalone question skips history");
    var missing = Retriever.Find(pair with { Question = "Why did he erase the diagram?" }, passages, [], frames);
    Require(missing.SpeechStatus == EvidenceStatus.Missing && missing.Frames.Count == 0, "missing evidence stays empty");
    var noImages = Retriever.Find(pair, passages, [], []);
    Require(noImages.SpeechStatus == EvidenceStatus.Found && noImages.VisualStatus == EvidenceStatus.Missing,
        "speech survives a missing image");
    var expired = Retriever.Find(pair with { AskedAt = origin.AddHours(48).AddMinutes(1) }, passages, [], frames);
    Require(expired.SpeechStatus == EvidenceStatus.Missing && expired.Frames.Count == 0, "expired evidence is excluded");
    var duplicate = Speech(15, lecture, 80, 82, passages[1].Text);
    var ambiguous = Retriever.Find(pair with { AskedAt = origin.AddSeconds(100) }, [.. passages, duplicate], [], frames);
    Require(ambiguous.SpeechStatus == EvidenceStatus.Ambiguous && ambiguous.Frames.Count == 0, "two matching moments remain ambiguous");
    var paraphrase = Retriever.Find(pair with { Question = "Why did he lower the total?" }, passages, [], frames);
    Require(paraphrase.Transcript.Any(row => row.Id == Id(12)), "lower the total retrieves the subtraction explanation");
    var decision = new RetrievalRequest("Are we launching Friday?", origin.AddMinutes(24), meeting, target.App.Id);
    var meetingResult = Retriever.Find(decision, passages, [], frames);
    Require(meetingResult.Path == EvidencePath.TranscriptOnly && meetingResult.Transcript.Select(row => row.Id)
        .SequenceEqual(new[] { Id(31), Id(32), Id(33) }), "meeting includes proposal, QA delay, and later conditional resolution");
    Console.WriteLine($"MEETING latest evidence: {meetingResult.Transcript.Last().Text}");
    var beforeDecision = Retriever.Find(decision with { AskedAt = origin.AddMinutes(20) }, passages, [], []);
    Require(beforeDecision.Transcript.Select(row => row.Id).SequenceEqual(new[] { Id(31), Id(32) }),
        "meeting query before the later update sees only the proposal and delay");
}

static Guid Id(int number) => new(number, 0, 0, new byte[8]);

static void BenchmarkSemantic()
{
    var now = DateTimeOffset.UtcNow;
    var session = Id(100);
    var source = new AudioSource(1, now.UtcDateTime, "Benchmark");
    var speech = Enumerable.Range(0, 512).Select(i => new TranscriptChunk(Id(i + 1), source,
        now.AddSeconds(-3 * (513 - i)), now.AddSeconds(-3 * (513 - i) + 2),
        i == 42 ? "Excess rainfall flooded the fields and destroyed the harvest." :
            $"The catalog records the position of distant star number {i}.")
        { CaptureSessionId = session, CaptureAppId = "fixture" }).ToArray();
    var request = new RetrievalRequest("Why did the lecturer say crops were ruined by too much rain?", now, session, "fixture");
    void Lookup()
    {
        var result = Retriever.Find(request, speech, [], []);
        if (!result.Transcript.Any(row => row.Id == speech[42].Id)) throw new InvalidOperationException("Benchmark missed its labeled passage.");
    }
    var start = Stopwatch.GetTimestamp();
    Lookup();
    Console.WriteLine($"TIME cold semantic / 512 same-session chunks including model load: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms");
    Measure("warm semantic / 512 same-session chunks", Lookup, 50);
}

static void Report(string label, IEnumerable<TranscriptChunk> speech, IEnumerable<AutomaticScreenObservation> frames,
    Guid expectedSpeech, Guid expectedFrame)
{
    var transcript = speech.Select(row => row.Id).ToArray();
    var images = frames.Select(row => row.FrameId).ToArray();
    Console.WriteLine($"{label} expected passage={transcript.Contains(expectedSpeech)} frame={images.Contains(expectedFrame)}");
    Console.WriteLine($"  transcript IDs: {string.Join(", ", transcript)}");
    Console.WriteLine($"  frame IDs:      {string.Join(", ", images)}");
}

static void Require(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException($"FAIL {label}");
    Console.WriteLine($"PASS {label}");
}

static void Measure(string label, Action action, int iterations = 100)
{
    action();
    var elapsed = new double[iterations];
    for (var i = 0; i < iterations; i++)
    {
        var start = Stopwatch.GetTimestamp();
        action();
        elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    Array.Sort(elapsed);
    Console.WriteLine($"TIME {label}: p50 {elapsed[iterations / 2]:F3} ms, p95 {elapsed[(int)Math.Ceiling(iterations * .95) - 1]:F3} ms");
}
