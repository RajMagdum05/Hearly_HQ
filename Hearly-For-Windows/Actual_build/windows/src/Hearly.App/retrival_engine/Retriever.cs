using System.Text.RegularExpressions;
using Hearly.App;
using Hearly.Listen;

namespace Hearly.Retrieval;

internal enum EvidencePath { QuestionOnly, TranscriptOnly, ScreenshotAndTranscript }
internal enum EvidenceStatus { NotRequired, Found, Missing, Ambiguous, Candidate }
internal enum FrameSelection { Single, BeforeAfter }

internal sealed record RetrievalRequest(string Question, DateTimeOffset AskedAt, Guid? SessionId,
    string? AppId, FrameSelection Frames = FrameSelection.Single, bool FollowDiscussion = false);

internal sealed record RetrievalResult(string Question, EvidencePath Path, Guid? SessionId,
    EvidenceStatus SpeechStatus, EvidenceStatus VisualStatus, IReadOnlyList<TranscriptChunk> Transcript,
    IReadOnlyList<AutomaticScreenObservation> Frames)
{
    internal IReadOnlyList<ScreenTextRecord> ScreenText { get; init; } = [];
}

internal static partial class Retriever
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "he", "she", "they", "we", "it", "is", "are", "did", "do", "why", "what",
        "when", "how", "this", "that", "on", "in", "to", "of", "from", "and", "for", "me", "about", "now"
    };

    internal static RetrievalResult Find(RetrievalRequest request, IReadOnlyList<TranscriptChunk> transcript,
        IReadOnlyList<ScreenTextRecord> ocr, IReadOnlyList<AutomaticScreenObservation> frames, CancellationToken cancellation = default)
    {
        var path = Route(request.Question, request.Frames);
        var result = new RetrievalResult(request.Question, path, request.SessionId,
            path == EvidencePath.QuestionOnly ? EvidenceStatus.NotRequired : EvidenceStatus.Missing,
            path == EvidencePath.ScreenshotAndTranscript ? EvidenceStatus.Missing : EvidenceStatus.NotRequired, [], []);
        if (path == EvidencePath.QuestionOnly || request.SessionId is null || request.AppId is null) return result;

        bool InScope(Guid session, string? app) => session == request.SessionId &&
            string.Equals(app, request.AppId, StringComparison.OrdinalIgnoreCase);
        var speech = transcript.Where(row => InScope(row.CaptureSessionId, row.CaptureAppId) &&
            row.EndUtc <= request.AskedAt && row.ExpiresUtc > request.AskedAt).ToArray();
        if (SessionSummary().IsMatch(request.Question) && path == EvidencePath.TranscriptOnly)
        {
            var ordered = speech.OrderBy(row => row.StartUtc).ThenBy(row => row.Id).ToArray();
            var sample = ordered.Length <= 12 ? ordered : Enumerable.Range(0, 12)
                .Select(index => ordered[(int)((long)index * (ordered.Length - 1) / 11)]).ToArray();
            return result with { Transcript = sample, SpeechStatus = sample.Length == 0 ? EvidenceStatus.Missing : EvidenceStatus.Found };
        }
        var images = frames.Where(frame => InScope(frame.CaptureSessionId, frame.Target.App.Id) &&
            frame.CapturedAt <= request.AskedAt &&
            frame.CapturedAt + AutomaticScreenHistory.ArchiveRetention > request.AskedAt).ToArray();
        var text = ocr.Where(row => InScope(row.CaptureSessionId, row.AppId) && row.CapturedAt <= request.AskedAt &&
            row.CapturedAt + ScreenTextIndex.Retention > request.AskedAt).ToArray();

        var query = Terms(request.Question);
        int Score(string value) => Terms(value).Count(query.Contains);
        var namedPair = NamedTransition().Match(request.Question);
        if (request.Frames == FrameSelection.BeforeAfter && namedPair.Success)
        {
            var left = Terms(namedPair.Groups[1].Value);
            var right = Terms(namedPair.Groups[2].Value);
            var indexed = images.ToDictionary(frame => frame.FrameId);
            var labels = text.Where(row => indexed.ContainsKey(row.FrameId)).Select(row =>
                (Frame: indexed[row.FrameId], Words: Terms(row.Text))).ToArray();
            var pairs = from before in labels where left.Count > 0 && left.IsSubsetOf(before.Words)
                        from after in labels where right.Count > 0 && right.IsSubsetOf(after.Words) &&
                            after.Frame.Target == before.Frame.Target && after.Frame.CapturedAt > before.Frame.CapturedAt
                        select (before.Frame, After: after.Frame);
            var matches = pairs.Take(2).ToArray();
            if (matches.Length == 1)
            {
                var (first, last) = matches[0];
                var neighbors = speech.Where(row => new[] { first, last }.Any(frame =>
                    Distance(frame.CapturedAt, row.StartUtc, row.EndUtc) <= TimeSpan.FromSeconds(5)))
                    .OrderBy(row => row.StartUtc).ThenBy(row => row.Id).Take(12).ToArray();
                return result with { Frames = [first, last], VisualStatus = EvidenceStatus.Candidate,
                    Transcript = neighbors, SpeechStatus = neighbors.Length > 0 ? EvidenceStatus.Found : EvidenceStatus.Missing };
            }
        }
        bool justNow = request.Question.Contains("just now", StringComparison.OrdinalIgnoreCase);
        var lexical = speech.Select(row => (Row: row, Score: Score(row.Text))).ToArray();
        var targetTime = ScreenEvidenceFinder.FindTime(request.Question, request.AskedAt);
        var useSemantic = targetTime is null && lexical.Length > 0 && lexical.Max(hit => hit.Score) <= 1;
        var semantic = useSemantic ? LocalSemanticSearch.Rank(request.Question, speech, cancellation) : [];
        int PassageScore(TranscriptChunk row, int lexicalScore)
        {
            if (!semantic.TryGetValue(row.Id, out var similarity)) return lexicalScore * 100;
            if (lexicalScore == 0 && similarity < .40f) return 0;
            return lexicalScore * 45 + (int)Math.Round(Math.Max(0, similarity) * 100);
        }
        var anchors = lexical.Select(hit => new Anchor(hit.Row.StartUtc, hit.Row.EndUtc, PassageScore(hit.Row, hit.Score), null));
        if (path == EvidencePath.ScreenshotAndTranscript && request.Frames == FrameSelection.Single)
            anchors = anchors.Concat(text.Select(row => new Anchor(row.CapturedAt, row.CapturedAt, Score(row.Text) * 100, row.FrameId)));
        if (targetTime is { } time && !justNow)
            anchors = anchors.Where(a => Distance(time, a.Start, a.End) <= TimeSpan.FromSeconds(90))
                .Select(a => a with { Score = 1 + Math.Min(25, a.Score / 10) + (int)(90 - Distance(time, a.Start, a.End).TotalSeconds) });
        var ranked = anchors.Where(anchor => anchor.Score > 0 ||
                justNow && anchor.End >= request.AskedAt.AddSeconds(-45))
            .OrderByDescending(anchor => justNow && anchor.End >= request.AskedAt.AddSeconds(-45))
            .ThenByDescending(anchor => anchor.Score).ThenByDescending(anchor => anchor.Start).ThenBy(anchor => anchor.FrameId).ToArray();
        if (ranked.Length == 0) return result;
        var anchor = ranked[0];
        if (!justNow && ranked.Any(other => anchor.Score - other.Score <= (useSemantic ? 4 : 0) &&
                Distance(other.Start, anchor.Start, anchor.End) > TimeSpan.FromSeconds(25)))
            return result with { SpeechStatus = EvidenceStatus.Ambiguous };

        var start = anchor.Start.AddSeconds(-8);
        var discussion = request.FollowDiscussion || DecisionQuestion().IsMatch(request.Question);
        var end = discussion ? anchor.End.AddMinutes(30) : anchor.End.AddSeconds(10);
        if (discussion)
        {
            var boundary = speech.Where(row => row.StartUtc > anchor.End && TopicChange().IsMatch(row.Text))
                .Select(row => (DateTimeOffset?)row.StartUtc).Min();
            if (boundary.HasValue && boundary <= end) end = boundary.Value.AddTicks(-1);
        }
        var passages = speech.Where(row => row.StartUtc <= end && row.EndUtc >= start)
            .OrderBy(row => row.StartUtc).ThenBy(row => row.Id).ToArray();
        // Bound the result without dropping the topic anchor when a discussion runs long.
        if (passages.Length > 12)
            passages = discussion ? passages.OrderByDescending(row => row.StartUtc <= anchor.End && row.EndUtc >= anchor.Start)
                .ThenByDescending(row => Score(row.Text) > 0 || Resolution().IsMatch(row.Text))
                .ThenByDescending(row => row.StartUtc).Take(12).OrderBy(row => row.StartUtc).ThenBy(row => row.Id).ToArray() : passages
                .OrderBy(row => Distance(row.StartUtc, anchor.Start, anchor.End)).Take(12)
                .OrderBy(row => row.StartUtc).ToArray();
        result = result with { Transcript = passages, SpeechStatus = passages.Length > 0 ? EvidenceStatus.Found : EvidenceStatus.Missing,
            ScreenText = anchor.FrameId is Guid ocrId ? text.Where(row => row.FrameId == ocrId).Take(1).ToArray() : [] };
        if (path != EvidencePath.ScreenshotAndTranscript) return result;
        if (anchor.FrameId is Guid exact && !images.Any(frame => frame.FrameId == exact)) return result;

        var nearby = images.Where(frame => frame.CapturedAt >= anchor.Start.AddSeconds(-18) &&
            frame.CapturedAt <= anchor.End.AddSeconds(12)).OrderBy(frame => frame.CapturedAt).ThenBy(frame => frame.FrameId).ToArray();
        var ocrScores = text.GroupBy(row => row.FrameId).ToDictionary(rows => rows.Key, rows => rows.Max(row => Score(row.Text)));
        if (request.Frames == FrameSelection.BeforeAfter)
        {
            var before = nearby.LastOrDefault(frame => frame.CapturedAt <= anchor.Start);
            var after = before is null ? null : nearby.FirstOrDefault(frame => frame.CapturedAt >= anchor.End &&
                frame.CapturedAt > before.CapturedAt && frame.Target == before.Target);
            if (before is not null && after is not null)
                return result with { Frames = [before, after], VisualStatus = EvidenceStatus.Candidate };
        }

        var best = nearby.OrderByDescending(frame => frame.FrameId == anchor.FrameId)
            .ThenByDescending(frame => ocrScores.GetValueOrDefault(frame.FrameId))
            .ThenBy(frame => Distance(frame.CapturedAt, anchor.Start, anchor.End))
            .ThenBy(frame => frame.CapturedAt).FirstOrDefault();
        return best is null ? result : result with { Frames = [best], VisualStatus = EvidenceStatus.Candidate };
    }

    internal static EvidencePath Route(string question, FrameSelection frames = FrameSelection.Single)
    {
        if (frames == FrameSelection.Single && GeneralDefinition().IsMatch(question) && !SourceReference().IsMatch(question)
            && !Pointing().IsMatch(question)) return EvidencePath.QuestionOnly;
        if (frames == FrameSelection.BeforeAfter || VisualReference().IsMatch(question)) return EvidencePath.ScreenshotAndTranscript;
        return SourceReference().IsMatch(question) ? EvidencePath.TranscriptOnly : EvidencePath.QuestionOnly;
    }

    internal static HashSet<string> Terms(string text) => Word().Matches(text.ToLowerInvariant())
        .Select(match => match.Value switch
        {
            "two" => "2", "vertices" => "vertex", "launching" => "launch",
            "subtracted" or "subtracting" => "subtract", "removes" or "removed" => "remove",
            "lower" or "lowered" or "deduct" or "deducted" or "decrease" => "subtract",
            "sum" or "aggregate" => "total", "decided" or "decision" => "decide",
            "agreed" => "agree", "deadline" or "due" => "deadline",
            "marking" or "marked" => "mark", _ => match.Value
        }).Where(word => !StopWords.Contains(word)).ToHashSet(StringComparer.Ordinal);

    private static TimeSpan Distance(DateTimeOffset time, DateTimeOffset start, DateTimeOffset end) =>
        time < start ? start - time : time > end ? time - end : TimeSpan.Zero;

    private sealed record Anchor(DateTimeOffset Start, DateTimeOffset End, int Score, Guid? FrameId);

    [GeneratedRegex(@"[\p{L}\p{N}_]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\b(?:slide|diagram|screenshot|screen|this box|what changed)\b", RegexOptions.IgnoreCase)]
    private static partial Regex VisualReference();

    [GeneratedRegex(@"\b(?:he|she|lecturer|teacher|speaker|professor|presenter|just now|earlier|minutes? ago|hours? ago|days? ago|yesterday|(?:the|our|this|last) (?:meeting|lecture|call|class)|(?:did|have|are|will|should) we|(?:did|were|are) they|who (?:owns|promised|agreed|volunteered)|what (?:was decided|did I miss)|action items|was assigned|was the deadline|they said|we discussed)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SourceReference();
    [GeneratedRegex(@"^\s*(?:what (?:is|are) (?:a|an)|teach me|define|explain (?:a|an|how))\b", RegexOptions.IgnoreCase)]
    private static partial Regex GeneralDefinition();
    [GeneratedRegex(@"\b(?:this|that|my|previous|current|on screen)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Pointing();

    [GeneratedRegex(@"\b(?:did we (?:agree|decide)|are we (?:launching|shipping)|is the launch)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DecisionQuestion();

    [GeneratedRegex(@"\b(?:(?:summari[sz]e|recap) (?:our|the|this|last) (?:lecture|meeting|call)|what did I miss)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SessionSummary();
    [GeneratedRegex(@"\b(?:next (?:item|topic)|moving on to|switching (?:topics|gears)|on a separate (?:note|topic))\b", RegexOptions.IgnoreCase)]
    private static partial Regex TopicChange();
    [GeneratedRegex(@"\b(?:changed?|transition(?:ed)?)\s+from\s+(.+?)\s+to\s+(.+?)[?!.]*$", RegexOptions.IgnoreCase)]
    private static partial Regex NamedTransition();
    [GeneratedRegex(@"\b(?:agree[d]?|decided|instead|confirm|signs? off|approved|conditional|deadline|postponed)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Resolution();
}
