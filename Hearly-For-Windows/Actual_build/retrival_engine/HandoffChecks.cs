using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Hearly.App;
using Hearly.Listen;
using Hearly.Retrieval;

internal static class HandoffChecks
{
    internal static async Task VerifyImages(IReadOnlyList<ScreenModelImage> images, IReadOnlyList<TranscriptChunk> passages)
    {
        using var handler = new ImageHandler(images.Select(image => image.SourceId).ToArray());
        using var http = new HttpClient(handler);
        var models = new ScreenQuestionModels(http, "fixture", "fixture", "fixture");
        var reply = await models.AnswerAsync("What changed between these slides?", images, passages, [], default);
        Check(reply == "fixture answer" && handler.CheckedVision && handler.CheckedTeacher &&
            images.All(image => !image.Frame.HasPixels), "selected archived pixels reach vision, referenced observations reach teacher, and pixels are released");
    }

    private sealed class ImageHandler(string[] sourceIds) : HttpMessageHandler
    {
        internal bool CheckedVision, CheckedTeacher;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var json = await JsonDocument.ParseAsync(await request.Content!.ReadAsStreamAsync(token), cancellationToken: token);
            object response;
            if (json.RootElement.TryGetProperty("contents", out var contents))
            {
                var parts = contents[0].GetProperty("parts").EnumerateArray().ToArray();
                for (var index = 0; index < sourceIds.Length; index++)
                {
                    var label = parts[index * 2 + 1].GetProperty("text").GetString()!;
                    var png = parts[index * 2 + 2].GetProperty("inline_data").GetProperty("data").GetBytesFromBase64();
                    if (!label.Contains(sourceIds[index]) || png.Length < 24 || png[1] != 80 || png[2] != 78 || png[3] != 71)
                        throw new InvalidDataException("Invalid vision source ID or image bytes.");
                }
                CheckedVision = parts.Length == 1 + sourceIds.Length * 2;
                var payload = JsonSerializer.Serialize(new { facts = new[] { new { text = "Fixture observation.", sourceIds } } });
                response = new { candidates = new[] { new { content = new { parts = new[] { new { text = payload } } } } } };
            }
            else
            {
                var packet = json.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
                using var evidence = JsonDocument.Parse(packet);
                CheckedTeacher = evidence.RootElement.GetProperty("facts")[0].GetProperty("SourceIds")
                    .EnumerateArray().Select(id => id.GetString()).SequenceEqual(sourceIds);
                response = new { choices = new[] { new { message = new { content = "fixture answer" } } } };
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(response)) };
        }
    }

    internal static async Task Run()
    {
        var now = DateTimeOffset.UtcNow;
        var session = Guid.NewGuid();
        var other = Guid.NewGuid();
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "lecture" };
        TranscriptChunk Row(Guid scope, string app, int seconds, string value) =>
            new(Guid.NewGuid(), new AudioSource(1, now.UtcDateTime, app), now.AddSeconds(seconds - 2),
                now.AddSeconds(seconds), value) { CaptureSessionId = scope, CaptureAppId = app };
        var right = Row(session, "lecture", -200, "Excess rainfall flooded the fields and destroyed the harvest.");
        var distractor = Row(session, "lecture", -30, "The telescope collected light from a distant galaxy.");
        var hidden = Row(other, "blocked", -210, "Private unrelated meeting.");
        var future = Row(session, "lecture", 50, "Future capture.");
        TranscriptChunk[] rows = [right, distractor, hidden, future];
        const string query = "Why did the lecturer say crops were ruined by too much rain?";
        QuestionEvidence Lookup(IEnumerable<TranscriptChunk> data, string q = query) =>
            QuestionRetrieval.Select(q, now, session, "lecture", allowed, data.ToArray(), [], []);
        var match = Lookup(rows);
        Check(match.Clarification is null && match.Sources.Transcript.Select(row => row.Id).SequenceEqual([right.Id]),
            "semantic retrieval finds the crop explanation across different wording");
        await Task.WhenAll(Enumerable.Range(0, 24).Select(index => Task.Run(() =>
        {
            var shuffled = rows.OrderBy(row => Mix(row.Id, index)).ToArray();
            if (!Lookup(shuffled).Sources.Transcript.Select(row => row.Id).SequenceEqual([right.Id]))
                throw new InvalidOperationException("Concurrent retrieval changed source IDs.");
        })));
        Check(true, "24 concurrent input permutations return identical source IDs");
        var ambiguous = QuestionRetrieval.Select(query, now, null, null, allowed,
            [right, right with { CaptureSessionId = other }], [], []);
        Check(ambiguous.Clarification is not null && ambiguous.Sources.Transcript.Count == 0, "ambiguous session returns no payload");
        Check(QuestionRetrieval.Select(query, now, other, "blocked", allowed, rows, [], []).Sources.Transcript.Count == 0,
            "blocked source cannot reach the answer bundle");
        var crossSession = QuestionRetrieval.Select("What did the lecturer say about excess rainfall?", now, null, "lecture", allowed,
            [right, distractor with { CaptureSessionId = other }], [], []);
        Check(crossSession.Sources.CaptureSessionId == session && crossSession.Sources.Transcript.All(row => row.CaptureSessionId == session),
            "distinctive topic resolves a single past session");
        var old = now.AddHours(-25);
        var oldOcr = new ScreenTextRecord(Guid.NewGuid(), session, "lecture", right.Source, 0, old, "WALNUT Visited set", "en", []);
        var wordsOnly = QuestionRetrieval.Select("What was on the WALNUT slide?", now, session, "lecture", allowed, [], [oldOcr], []);
        Check(wordsOnly.Clarification is null && wordsOnly.Sources.ScreenText.Single().FrameId == oldOcr.FrameId &&
            wordsOnly.Sources.Frames.Count == 0, "OCR survives independently after the underlying image expires");
        foreach (var general in new[] { "Explain photosynthesis", "What is QA sign-off?", "Teach me compound interest", "How do I poach an egg?", "What is a screen reader?" })
            Check(Lookup(rows, general) is { Path: EvidencePath.QuestionOnly, Sources.Transcript.Count: 0 }, general);
        Check(QuestionRetrieval.NeedsSubject("explain me") && !QuestionRetrieval.NeedsSubject("explain meiosis"),
            "subjectless request distinguished from a named topic");
        var summary = Lookup(rows, "Summarize the lecture");
        Check(summary.Sources.Transcript.Count == 2 && summary.Sources.Transcript.All(row => row.CaptureSessionId == session),
            "overview excludes other sessions and future speech");
        var proposal = Row(session, "lecture", -100, "Let's aim for Friday.");
        var update = Row(session, "lecture", -70, "Monday if QA signs off.");
        var shift = Row(session, "lecture", -40, "Next topic, the catering contract.");
        var unrelated = Row(session, "lecture", -20, "Approved for Tuesday.");
        var decision = Lookup([proposal, update, shift, unrelated], "Did we agree on Friday?");
        Check(decision.Sources.Transcript.Select(row => row.Id).SequenceEqual([proposal.Id, update.Id]),
            "explicit topic change ends meeting decision context");
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        var model = new ScreenQuestionModels(http, null, "fixture", "fixture");
        var reply = await model.AnswerAsync(query, [], match.Sources.Transcript, [], default);
        using (var packet = JsonDocument.Parse(handler.Packet!))
        {
            var root = packet.RootElement;
            var passage = root.GetProperty("transcript").EnumerateArray().Single();
            Check(reply == "fixture answer" && root.GetProperty("question").GetString() == query &&
                passage.GetProperty("start").GetDateTimeOffset() == right.StartUtc &&
                passage.GetProperty("sourceId").GetString() == "t_" + right.Id.ToString("N") &&
                passage.GetProperty("session").GetGuid() == session && passage.GetProperty("text").GetString() == right.Text,
                "actual teacher HTTP payload carries exact question, excerpt, session, ID and capture time");
        }
        await model.AnswerAsync("Explain again", [], [], [], default, true, "Explain photosynthesis");
        using (var packet = JsonDocument.Parse(handler.Packet!))
        {
            var root = packet.RootElement;
            Check(root.GetProperty("mode").GetString() == "general" && root.GetProperty("transcript").GetArrayLength() == 0 &&
                root.GetProperty("previousTopic").GetString() == "Explain photosynthesis", "general follow-up sends only question and prior topic");
        }
        var calls = handler.Calls;
        Check(await model.AnswerAsync(query, [], [], [], default) is null && handler.Calls == calls, "empty grounded evidence skips teacher");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { await model.AnswerAsync(query, [], [right], [], cancelled.Token); throw new InvalidOperationException("Cancellation ignored"); }
        catch (OperationCanceledException) { Check(handler.Calls == calls, "cancelled request does not call teacher"); }
        var dir = Directory.CreateTempSubdirectory("hearly-retrieval-store-");
        try
        {
            var store = new LocalTranscriptStore(dir.FullName);
            Check(store.Save(right) && store.ReadRecent().Single().Id == right.Id, "capture writer to retrieval reader");
            var cached = store.ReadRecent().Single();
            Check(ReferenceEquals(cached, store.ReadRecent().Single()), "warm store reuses parsed passage");
            Check(store.Save(right with { Text = "Updated passage." }) && store.ReadRecent().Single().Text == "Updated passage.",
                "rewriting a passage invalidates cached text");
            Check(store.Delete(right.Id) && store.ReadRecent().Count == 0, "deleting a passage removes it from warm lookup");
        }
        finally { foreach (var file in dir.EnumerateFiles()) file.Delete(); dir.Delete(); }
    }

    private static int Mix(Guid id, int seed) => HashCode.Combine(id, seed);
    private static void Check(bool pass, string label)
    {
        if (!pass) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        internal string? Packet;
        internal int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Packet = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"choices":[{"message":{"content":"fixture answer"}}]}""", Encoding.UTF8, "application/json")
            };
        }
    }
}
