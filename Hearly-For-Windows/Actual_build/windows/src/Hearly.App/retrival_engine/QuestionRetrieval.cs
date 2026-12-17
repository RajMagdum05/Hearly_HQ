using System.Text.RegularExpressions;
using Hearly.Listen;
using Hearly.Retrieval;

namespace Hearly.App;

internal sealed record QuestionEvidence(EvidencePath Path, ScreenEvidence Sources, string? Clarification = null);

internal static partial class QuestionRetrieval
{
    internal static bool NeedsSubject(string question) => NoSubject().IsMatch(question);
    internal static FrameSelection Selection(string question) =>
        Compare().IsMatch(question) ? FrameSelection.BeforeAfter : FrameSelection.Single;

    internal static QuestionEvidence Select(string question, DateTimeOffset now, Guid? activeSession, string? appId,
        IReadOnlySet<string> allowed, IReadOnlyList<TranscriptChunk> speech, IReadOnlyList<ScreenTextRecord> ocr,
        IReadOnlyList<AutomaticScreenObservation> images, CancellationToken cancellation = default)
    {
        var selection = Selection(question);
        var route = Retriever.Route(question, selection);
        var empty = ScreenEvidence.Missing(now);
        if (route == EvidencePath.QuestionOnly) return new(route, empty);
        var liveOcr = ocr.Where(row => row.CapturedAt <= now && row.CapturedAt + ScreenTextIndex.Retention > now).ToArray();
        var liveFrames = images.Where(row => row.CapturedAt <= now && row.CapturedAt + AutomaticScreenHistory.ArchiveRetention > now).ToArray();
        var appBySession = liveOcr.Select(row => (row.CaptureSessionId, row.AppId))
            .Concat(liveFrames.Select(row => (row.CaptureSessionId, row.Target.App.Id)))
            .GroupBy(key => key.CaptureSessionId).Where(group => group.Select(key => key.Item2)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Item2);
        speech = speech.Select(row => row.CaptureAppId is null && appBySession.TryGetValue(row.CaptureSessionId, out var known)
            ? row with { CaptureAppId = known } : row).ToArray();
        var scopes = speech.Where(row => row.EndUtc <= now && row.ExpiresUtc > now)
            .Select(row => (Session: row.CaptureSessionId, App: row.CaptureAppId))
            .Concat(liveFrames.Select(row => (row.CaptureSessionId, (string?)row.Target.App.Id)))
            .Concat(liveOcr.Select(row => (row.CaptureSessionId, (string?)row.AppId)))
            .Where(key => key.Item1 != Guid.Empty && key.Item2 is not null && allowed.Contains(key.Item2)
                && (appId is null || string.Equals(key.Item2, appId, StringComparison.OrdinalIgnoreCase))
                && (activeSession is null || key.Item1 == activeSession)).Distinct().ToArray();
        if (scopes.Length > 1)
        {
            var query = Retriever.Terms(question);
            var candidates = speech.Where(row => row.EndUtc <= now && row.ExpiresUtc > now)
                .Select(row => (row.CaptureSessionId, row.CaptureAppId, row.Text))
                .Concat(liveOcr.Select(row => (row.CaptureSessionId, (string?)row.AppId, row.Text)))
                .Where(row => scopes.Contains((row.Item1, row.Item2)))
                .GroupBy(row => (row.Item1, row.Item2))
                .Select(group => (Key: group.Key, Score: group.Max(row => Retriever.Terms(row.Text).Count(query.Contains))))
                .OrderByDescending(row => row.Score).Take(2).ToArray();
            if (candidates.Length > 0 && candidates[0].Score >= 2 &&
                (candidates.Length == 1 || candidates[0].Score >= candidates[1].Score + 2))
                scopes = [candidates[0].Key];
        }
        if (scopes.Length != 1) return new(route, empty, scopes.Length == 0
            ? "I couldn't find captured evidence for this source."
            : "Which lecture or meeting did you mean? Select its source and ask again.");
        var (session, app) = scopes[0];
        var result = Retriever.Find(new(question, now, session, app, selection), speech, ocr, images, cancellation);
        if (result.SpeechStatus == EvidenceStatus.Ambiguous)
            return new(route, empty, "I found more than one matching moment. Which example or time did you mean?");
        if (result.Transcript.Count == 0 && result.Frames.Count == 0 && result.ScreenText.Count == 0)
            return new(route, empty, "I couldn't find a passage or screenshot that supports this question.");
        var ids = result.Frames.Select(frame => frame.FrameId).ToHashSet();
        ids.UnionWith(result.ScreenText.Select(row => row.FrameId));
        var selectedText = ocr.Where(row => row.CaptureSessionId == session && ids.Contains(row.FrameId)
            && string.Equals(row.AppId, app, StringComparison.OrdinalIgnoreCase)
            && row.CapturedAt <= now && row.CapturedAt + ScreenTextIndex.Retention > now).ToArray();
        var evidence = new ScreenEvidence(result.Transcript.FirstOrDefault()?.StartUtc ?? result.Frames.FirstOrDefault()?.CapturedAt ?? selectedText.First().CapturedAt,
            session, app!, result.Transcript, selectedText,
            result.Frames.Select(frame => new ScreenEvidenceFrame(frame, "candidate from matching capture session and time")).ToArray(),
            result.Frames.Count > 0 ? VisualEvidenceState.Available : VisualEvidenceState.Unavailable);
        return new(route, evidence);
    }

    [GeneratedRegex(@"^\s*(?:please\s+)?(?:explain(?:\s+(?:it|this|that|me|to me|again))?|tell me more|why|how so|why is (?:it|that) important|how did (?:he|she|they) do that|can you explain)\s*[?.!]*\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NoSubject();
    [GeneratedRegex(@"\b(?:before and after|what changed|why did (?:he|she|they) (?:subtract|move|shift|erase)|how did (?:the|this) (?:slide|diagram|window) change)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Compare();
}

public partial class App
{
    private Task<QuestionEvidence> RetrieveQuestionAsync(string question, QuestionContext? context, CancellationToken token, PreviousQuestion? previous)
    {
        var now = ScreenExpiryNow();
        var route = Retriever.Route(question, QuestionRetrieval.Selection(question));
        if (route == EvidencePath.QuestionOnly) return Task.FromResult(new QuestionEvidence(route, ScreenEvidence.Missing(now)));
        var allowed = _capturePermissions?.List([]).Where(row => row.Permission == CapturePermission.Allowed)
            .Select(row => row.App.Id).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new(StringComparer.OrdinalIgnoreCase);
        var monitors = _backgroundMonitors.Values.Where(m => !m.Completion.IsCompleted).Take(2).ToArray();
        var session = monitors.Length == 1 ? monitors[0].CaptureSessionId : (Guid?)null;
        var app = session.HasValue ? _activeCaptureApp?.Id : context?.ScreenTarget?.App.Id;
        if (previous is { Session: var prior } && prior != Guid.Empty)
        {
            session = prior;
            app = previous.App;
        }
        return Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var speech = _transcriptStore.ReadRecent(token);
            token.ThrowIfCancellationRequested();
            var visuals = route == EvidencePath.ScreenshotAndTranscript;
            var result = QuestionRetrieval.Select(question, now, session, app, allowed, speech,
                visuals ? _screenTextIndex?.Read() ?? [] : [], visuals ? _automaticScreenHistory.Read() : [], token);
            token.ThrowIfCancellationRequested();
            return result;
        }, token);
    }
}
