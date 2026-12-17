using System.IO;
using System.Text.Json;
using Hearly.Listen;

namespace Hearly.App;

internal sealed record ScreenTextWord(string Text, double X, double Y, double Width, double Height);
internal sealed record ScreenTextLine(string Text, ScreenTextWord[] Words);
internal sealed record ScreenTextRecord(Guid FrameId, Guid CaptureSessionId, string AppId, AudioSource Source,
    long WindowHandle, DateTimeOffset CapturedAt, string Text, string Language, ScreenTextLine[] Lines)
{
    public string Provenance => "Windows.Media.Ocr";
    public bool PunctuationVerified => false;
}

internal sealed class ScreenTextIndex(string directory, Func<DateTimeOffset> clock)
{
    internal static readonly TimeSpan Retention = TimeSpan.FromHours(48);
    private readonly object _gate = new();

    internal void Save(ScreenTextRecord record)
    {
        lock (_gate)
        {
            if (record.CapturedAt + Retention <= clock()) return;
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{record.CapturedAt.UtcTicks:D19}-{record.FrameId:N}.json");
            var staged = path + ".tmp";
            try
            {
                File.WriteAllText(staged, JsonSerializer.Serialize(record));
                File.Move(staged, path, true);
            }
            finally { File.Delete(staged); }
        }
    }

    internal IReadOnlyList<ScreenTextRecord> Read(string? term = null)
    {
        lock (_gate)
        {
            PurgeExpired();
            if (!Directory.Exists(directory)) return [];
            var found = new List<ScreenTextRecord>();
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                try
                {
                    if (JsonSerializer.Deserialize<ScreenTextRecord>(File.ReadAllText(path)) is { } record &&
                        record.CapturedAt + Retention > clock() &&
                        (term is null || record.Text.Contains(term, StringComparison.OrdinalIgnoreCase)))
                        found.Add(record);
                }
                catch (JsonException) { }
            }
            return found.OrderBy(record => record.CapturedAt).ToArray();
        }
    }

    /// <summary>Deletes the text read from one frame, with the frame (History's delete).</summary>
    internal void Delete(Guid frameId)
    {
        lock (_gate)
        {
            if (!Directory.Exists(directory)) return;
            foreach (var path in Directory.GetFiles(directory, $"*-{frameId:N}.json*")) File.Delete(path);
        }
    }

    internal void DeleteAll()
    {
        lock (_gate)
        {
            if (!Directory.Exists(directory)) return;
            foreach (var path in Directory.GetFiles(directory, "*.json*")) File.Delete(path);
        }
    }

    internal void PurgeExpired()
    {
        lock (_gate)
        {
            if (!Directory.Exists(directory)) return;
            long cutoff = (clock() - Retention).UtcTicks;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json*"))
            {
                var name = Path.GetFileName(path);
                if (name.Length >= 20 && name[19] == '-' && long.TryParse(name.AsSpan(0, 19), out var ticks) &&
                    (ticks <= cutoff || name.EndsWith(".tmp", StringComparison.Ordinal)))
                    File.Delete(path);
            }
        }
    }
}
