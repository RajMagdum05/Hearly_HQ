using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Hearly.Listen;
using Hearly.Retrieval;

namespace Hearly.App;

internal sealed record CurrentQuestionSource(string AppId, Guid? SessionId);

internal sealed record CurrentTranscript(TranscriptChunk[] Spans, string State, string? Reason,
    DateTimeOffset? LatestTranscribed, DateTimeOffset? ProcessedThrough);

internal sealed record CurrentScreenshot(string State, string? Reason, ScreenModelImage? Image = null);

internal sealed partial record CurrentQuestionEvidence(Guid RequestId, string Question, DateTimeOffset Cutoff,
    CurrentQuestionSource? Source, CurrentTranscript Transcript, CurrentScreenshot Screenshot)
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StartAllowance = TimeSpan.FromSeconds(5);
    private const int MaxTranscriptBytes = 16 * 1024;
    internal const int MaxImageBytes = 1024 * 1024;

    internal static DateTimeOffset WindowStart(DateTimeOffset cutoff) => cutoff - Window;

    // Null preserves the existing general, historical and unresolved follow-up routes.
    internal static EvidencePath? Route(string question, bool explicitScreen, bool hasPlayback)
    {
        if (explicitScreen) return AudioOnly().IsMatch(question) ? EvidencePath.TranscriptOnly : EvidencePath.ScreenshotAndTranscript;
        if (!hasPlayback || ScreenQuestion.RefersToHistory(question) || QuestionRetrieval.NeedsSubject(question) ||
            QuestionRetrieval.Selection(question) == FrameSelection.BeforeAfter) return null;
        var path = Retriever.Route(question);
        if (path != EvidencePath.QuestionOnly && AudioOnly().IsMatch(question)) return EvidencePath.TranscriptOnly;
        if (path == EvidencePath.TranscriptOnly && LectureConfusion().IsMatch(question))
            return EvidencePath.ScreenshotAndTranscript;
        return path == EvidencePath.QuestionOnly ? null : path;
    }

    [GeneratedRegex(@"\b(?:what (?:he|she|the (?:teacher|lecturer|professor)) (?:is|was) (?:teaching|explaining|showing)|(?:i|we) missed (?:a|the|that) step)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LectureConfusion();

    [GeneratedRegex(@"\b(?:transcript|audio only|no (?:image|screenshot)|without (?:the |a )?(?:image|screenshot))\b", RegexOptions.IgnoreCase)]
    private static partial Regex AudioOnly();

    internal static CurrentTranscript SelectTranscript(CurrentQuestionSource? source, DateTimeOffset cutoff,
        DateTimeOffset now, IEnumerable<TranscriptChunk> rows, DateTimeOffset? processedThrough, bool pending,
        bool ambiguous = false, bool blocked = false, bool processingGap = false)
    {
        if (ambiguous) return new([], "ambiguous", "ambiguous_source", null, null);
        if (blocked) return new([], "unavailable", "blocked", null, null);
        if (source?.SessionId is not Guid session) return new([], "unavailable", "no_session", null, null);

        var start = WindowStart(cutoff);
        var earliest = start - StartAllowance;
        var overlap = rows.Where(row => row.CaptureSessionId == session &&
            string.Equals(row.CaptureAppId, source.AppId, StringComparison.OrdinalIgnoreCase) &&
            row.StartUtc < cutoff && row.EndUtc > start && row.EndUtc > row.StartUtc).ToArray();
        var eligible = overlap.Where(row => row.StartUtc >= earliest && row.EndUtc <= cutoff && row.ExpiresUtc > now)
            .OrderByDescending(row => row.EndUtc).ThenBy(row => row.StartUtc).ThenBy(row => row.Id);
        var kept = new List<TranscriptChunk>();
        var ids = new HashSet<Guid>();
        int bytes = 0;
        bool gap = processingGap;
        foreach (var row in eligible)
        {
            if (!ids.Add(row.Id) || kept.Any(other => (row.StartUtc == other.StartUtc || row.EndUtc == other.EndUtc) &&
                string.Equals(row.Text, other.Text, StringComparison.Ordinal))) continue;
            int size = Encoding.UTF8.GetByteCount(row.Text);
            if (bytes + size > MaxTranscriptBytes) { gap = true; break; }
            kept.Add(row);
            bytes += size;
        }

        gap |= overlap.Any(row => row.GapBefore || row.Interrupted || row.StartUtc < earliest || row.EndUtc > cutoff);
        var spans = kept.OrderBy(row => row.StartUtc).ThenBy(row => row.EndUtc).ToArray();
        var latest = spans.Length == 0 ? (DateTimeOffset?)null : spans.Max(row => row.EndUtc);
        if (processedThrough > cutoff) processedThrough = cutoff;
        if (pending) return new(spans, "stale", "asr_pending", latest, processedThrough);
        if (gap) return new(spans, "stale", "coverage_gap", latest, processedThrough);
        if (spans.Length > 0) return new(spans, "available", null, latest, processedThrough);
        return new([], "unavailable", overlap.Any(row => row.ExpiresUtc <= now) ? "expired" : "no_speech", null, processedThrough);
    }

    internal object Metadata() => new
    {
        version = 1, requestId = RequestId, scope = "current", clock = "utc", cutoffMs = Cutoff.ToUnixTimeMilliseconds(),
        source = Source is null ? null : new
        {
            appId = "app_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Source.AppId.ToUpperInvariant()))),
            sessionId = Source.SessionId
        },
        outcome = Transcript.Spans.Length > 0 || Screenshot.Image is not null ? "ready" :
            Transcript.State == "ambiguous" || Screenshot.State == "ambiguous" ? "clarify" : "insufficient",
        transcript = new { state = Transcript.State, reason = Transcript.Reason, windowStartMs = WindowStart(Cutoff).ToUnixTimeMilliseconds(),
            latestTranscribedMs = Transcript.LatestTranscribed?.ToUnixTimeMilliseconds(),
            processedThroughMs = Transcript.ProcessedThrough?.ToUnixTimeMilliseconds() },
        screenshot = new { state = Screenshot.State, reason = Screenshot.Reason,
            frame = Screenshot.Image is not { } image ? null : new { id = image.SourceId, kind = "current",
                capturedMs = image.Frame.CapturedAt.ToUnixTimeMilliseconds(), deltaMs = (image.Frame.CapturedAt - Cutoff).TotalMilliseconds,
                width = image.Frame.Width, height = image.Frame.Height, contentType = "image/png" } }
    };
}
