using System.Globalization;
using System.Text.RegularExpressions;
using Hearly.Listen;

namespace Hearly.App;

internal enum VisualEvidenceState { Available, Unavailable, ImageExpired }

internal sealed record ScreenEvidenceFrame(AutomaticScreenObservation Observation, string Reason);
internal sealed record ScreenEvidence(DateTimeOffset Moment, Guid CaptureSessionId, string AppId,
    IReadOnlyList<TranscriptChunk> Transcript, IReadOnlyList<ScreenTextRecord> ScreenText,
    IReadOnlyList<ScreenEvidenceFrame> Frames, VisualEvidenceState VisualState)
{
    internal static ScreenEvidence Missing(DateTimeOffset time) =>
        new(time, Guid.Empty, "", [], [], [], VisualEvidenceState.Unavailable);
}

internal static partial class ScreenEvidenceFinder
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "are", "about", "ago", "after", "before", "can", "changed", "did", "do",
        "explain", "find", "for", "from", "happened", "how", "i", "in", "is", "it", "just", "me",
        "minute", "minutes", "hour", "hours", "day", "days", "now", "on", "please", "screen", "show", "slide", "that", "the", "there",
        "this", "to", "was", "what", "when", "which", "with", "you"
    };
    private static readonly string[][] EquivalentTerms =
    [
        ["moving", "rolling", "sliding"], ["range", "subarray", "window"], ["cost", "complexity"],
        ["loop", "iteration", "repeat"], ["added", "inserted", "append"], ["punctuation", "semicolon"],
        ["sum", "total", "aggregate"], ["function", "procedure", "routine"]
    ];
    private static readonly string[] NumberWords =
       ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];

    internal static ScreenEvidence Find(string question, DateTimeOffset now,
        IReadOnlyList<TranscriptChunk> transcript, IReadOnlyList<ScreenTextRecord> ocr,
        IReadOnlyList<AutomaticScreenObservation> frames, Func<string, bool> allowed)
    {
        var targetTime = FindTime(question, now);
        var words = ReadWords(question);
        var text = ocr.Where(row => allowed(row.AppId)).ToArray();
        var images = frames.Where(frame => allowed(frame.Target.App.Id) &&
            frame.CapturedAt + AutomaticScreenHistory.ArchiveRetention > now).ToArray();
        var appIds = text.Select(row => (row.CaptureSessionId, row.AppId))
            .Concat(images.Select(frame => (frame.CaptureSessionId, frame.Target.App.Id)))
            .Where(row => row.CaptureSessionId != Guid.Empty)
            .GroupBy(row => row.CaptureSessionId)
            .ToDictionary(group => group.Key, group => group.First().Item2);
        string? AppOf(TranscriptChunk row) => row.CaptureAppId ?? appIds.GetValueOrDefault(row.CaptureSessionId);
        var speech = transcript.Where(row => AppOf(row) is { } app && allowed(app)).ToArray();
        var moments = speech.Select(row => new Moment(row.CaptureSessionId, AppOf(row)!, row.StartUtc, row.EndUtc, row.Text))
            .Concat(text.Select(row => new Moment(row.CaptureSessionId, row.AppId, row.CapturedAt, row.CapturedAt, row.Text)));
        if (targetTime.HasValue)
            moments = moments.Concat(images.Select(frame => new Moment(frame.CaptureSessionId,
                frame.Target.App.Id, frame.CapturedAt, frame.CapturedAt, "")));
        var winner = moments.Select(moment => (Moment: moment, Score: Score(words, moment.Text),
                Delta: Math.Abs(((targetTime ?? now) - moment.Start).TotalSeconds)))
            .Where(row => targetTime is null ? row.Score > 0 : row.Delta <= 90)
            .OrderByDescending(row => targetTime is null ? row.Score : row.Score / 4d - row.Delta / 12d)
            .ThenBy(row => row.Delta).FirstOrDefault().Moment;
        if (winner is null)
        {
            var missing = ScreenEvidence.Missing(targetTime ?? now);
            return targetTime is { } time && time + AutomaticScreenHistory.ArchiveRetention <= now
                ? missing with { VisualState = VisualEvidenceState.ImageExpired } : missing;
        }

        bool comparison = question.Contains("before", StringComparison.OrdinalIgnoreCase) ||
            question.Contains("changed", StringComparison.OrdinalIgnoreCase) ||
            question.Contains("after", StringComparison.OrdinalIgnoreCase);
        var padding = TimeSpan.FromSeconds(comparison ? 25 : 10);
        var start = winner.Start - padding;
        var end = winner.End + padding;
        var alignedText = text.Where(row => row.CaptureSessionId == winner.SessionId &&
            row.CapturedAt >= start && row.CapturedAt <= end).OrderByDescending(row => Score(words, row.Text)).Take(6).ToArray();
        var matchingText = alignedText.ToDictionary(row => row.FrameId, row => Score(words, row.Text));
        var alignedImages = images.Where(frame => frame.CaptureSessionId == winner.SessionId &&
            frame.CapturedAt >= start && frame.CapturedAt <= end).ToArray();
        var picked = alignedImages.OrderByDescending(frame => matchingText.GetValueOrDefault(frame.FrameId))
            .ThenBy(frame => Distance(frame.CapturedAt, winner.Start, winner.End)).Take(3)
            .OrderBy(frame => frame.CapturedAt).Select(frame => new ScreenEvidenceFrame(frame,
                matchingText.GetValueOrDefault(frame.FrameId) > 0 ? "matching OCR line and capture session" :
                "frame near the matched audio or screen timestamp")).ToArray();
        var neighboringSpeech = speech.Where(row => row.CaptureSessionId == winner.SessionId &&
            row.EndUtc >= start && row.StartUtc <= end).OrderBy(row => Distance(row.StartUtc, winner.Start, winner.End))
            .Take(8).OrderBy(row => row.StartUtc).ToArray();
        bool expired = winner.End + AutomaticScreenHistory.ArchiveRetention <= now ||
            alignedText.Any(row => row.CapturedAt + AutomaticScreenHistory.ArchiveRetention <= now);
        return new(winner.Start, winner.SessionId, winner.AppId, neighboringSpeech, alignedText, picked,
            picked.Length > 0 ? VisualEvidenceState.Available :
            expired ? VisualEvidenceState.ImageExpired : VisualEvidenceState.Unavailable);
    }

    private static double Distance(DateTimeOffset time, DateTimeOffset start, DateTimeOffset end) =>
        time < start ? (start - time).TotalSeconds : time > end ? (time - end).TotalSeconds : 0;

    private static int Score(HashSet<string> query, string text)
    {
        var words = ReadWords(text);
        int score = 0;
        foreach (var word in query)
        {
            if (words.Contains(word)) score += 4;
            else if (EquivalentTerms.Any(group => group.Contains(word) && group.Any(words.Contains))) score += 2;
        }
        return score;
    }

    private static HashSet<string> ReadWords(string value) =>
        Words().Matches(value.ToLowerInvariant()).Select(match => match.Value).Where(word => !StopWords.Contains(word))
            .ToHashSet(StringComparer.Ordinal);

    internal static DateTimeOffset? FindTime(string question, DateTimeOffset now)
    {
        if (question.Contains("just now", StringComparison.OrdinalIgnoreCase)) return now;
        var match = TimeAgo().Match(question);
        if (!match.Success) return null;
        var amount = match.Groups[1].Value.ToLowerInvariant();
        if (!int.TryParse(amount, CultureInfo.InvariantCulture, out var count)) count = Array.IndexOf(NumberWords, amount);
        if (count < 0) return null;
        var unit = match.Groups[2].Value.ToLowerInvariant();
        double minutes = (double)count * (unit.StartsWith("day") ? 1440 : unit.StartsWith("hour") ? 60 : 1);
        return minutes <= 7 * 1440 ? now.AddMinutes(-minutes) : null;
    }

    private sealed record Moment(Guid SessionId, string AppId, DateTimeOffset Start, DateTimeOffset End, string Text);

    [GeneratedRegex(@"[\p{L}\p{N}_]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();
    [GeneratedRegex(@"\b(\d{1,4}|one|two|three|four|five|six|seven|eight|nine|ten)\s+(minutes?|hours?|days?)\s+ago\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TimeAgo();
}
