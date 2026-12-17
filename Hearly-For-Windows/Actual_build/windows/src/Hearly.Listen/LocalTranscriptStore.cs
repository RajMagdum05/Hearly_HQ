using System.Globalization;
using System.Text.Json;

namespace Hearly.Listen;

public sealed record TranscriptChunk(Guid Id, AudioSource Source, DateTimeOffset StartUtc,
    DateTimeOffset EndUtc, string Text)
{
    public string? Language { get; init; }
    public string? Model { get; init; }
    public double? Confidence { get; init; }
    public Guid CaptureSessionId { get; init; }
    public string? CaptureAppId { get; init; }
    public bool GapBefore { get; init; }
    public bool Interrupted { get; init; }
    public DateTimeOffset ExpiresUtc => StartUtc + LocalTranscriptStore.Retention;
}

/// <summary>Local text-only rolling memory. Expiry is based on the original audio time.</summary>
public sealed class LocalTranscriptStore(string directory, TimeProvider? clock = null)
{
    public static readonly TimeSpan Retention = TimeSpan.FromHours(48);
    public static string DefaultDirectory =>
        Environment.GetEnvironmentVariable("HEARLY_ISOLATED_STT_TEST") == "1"
            ? Path.Combine(Path.GetTempPath(), "Hearly-Stt-Acceptance", "Transcripts")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearly", "Transcripts");
    private static readonly object Gate = new();
    private string CutoffFile => Path.Combine(directory, "deleted-through.ticks");
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, (DateTime Written, long Length, TranscriptChunk Chunk)> _parsed = new(StringComparer.OrdinalIgnoreCase);

    public bool Save(TranscriptChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        lock (Gate)
        {
            var now = _clock.GetUtcNow();
            if (string.IsNullOrWhiteSpace(chunk.Text) || chunk.StartUtc <= now - Retention ||
                chunk.StartUtc.UtcTicks <= ReadDeletionCutoff() ||
                chunk.EndUtc < chunk.StartUtc || chunk.EndUtc > now) return false;
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{chunk.StartUtc.UtcTicks:D19}-{chunk.Id:N}.json");
            var temp = path + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(chunk));
                File.Move(temp, path, overwrite: true);
                var file = new FileInfo(path);
                if (_parsed.Count < 8192 || _parsed.ContainsKey(file.FullName))
                    _parsed[file.FullName] = (file.LastWriteTimeUtc, file.Length, chunk);
                return true;
            }
            finally { File.Delete(temp); }
        }
    }

    public int PurgeExpired()
    {
        lock (Gate)
        {
            if (!Directory.Exists(directory)) return 0;
            var cutoff = Math.Max((_clock.GetUtcNow() - Retention).UtcTicks, ReadDeletionCutoff());
            int removed = 0;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json*"))
            {
                if (!TryGetTimestamp(path, out var ticks)) continue;
                // Abandoned temporary writes are never readable as transcript chunks.
                if (ticks <= cutoff || path.EndsWith(".json.tmp", StringComparison.Ordinal))
                {
                    File.Delete(path);
                    _parsed.Remove(path);
                    removed++;
                }
            }
            return removed;
        }
    }

    public int DeleteAll()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(directory);
            long cutoff = Math.Max(_clock.GetUtcNow().UtcTicks, ReadDeletionCutoff());
            var temp = CutoffFile + ".tmp";
            try
            {
                File.WriteAllText(temp, cutoff.ToString(CultureInfo.InvariantCulture));
                File.Move(temp, CutoffFile, overwrite: true);
            }
            finally { File.Delete(temp); }
            return PurgeExpired();
        }
    }

    /// <summary>Bytes on disk for each saved chunk, by chunk id (shown in History).</summary>
    public IReadOnlyDictionary<Guid, long> FileSizes()
    {
        lock (Gate)
        {
            var sizes = new Dictionary<Guid, long>();
            if (!Directory.Exists(directory)) return sizes;
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.json"))
            {
                if (!TryGetTimestamp(file.FullName, out _) || !Guid.TryParseExact(file.Name.AsSpan(20, 32), "N", out var id)) continue;
                sizes[id] = file.Length;
            }
            return sizes;
        }
    }

    /// <summary>Deletes one saved transcript chunk. False if it was not found (already expired or deleted).</summary>
    public bool Delete(Guid id)
    {
        lock (Gate)
        {
            if (!Directory.Exists(directory)) return false;
            bool removed = false;
            foreach (var path in Directory.GetFiles(directory, $"*-{id:N}.json"))
            {
                if (!TryGetTimestamp(path, out _)) continue;
                File.Delete(path);
                _parsed.Remove(path);
                removed = true;
            }
            return removed;
        }
    }

    private long ReadDeletionCutoff() => File.Exists(CutoffFile)
        ? long.Parse(File.ReadAllText(CutoffFile), CultureInfo.InvariantCulture) : 0;

    public IReadOnlyList<TranscriptChunk> ReadRecent() => ReadRecent(CancellationToken.None);

    public IReadOnlyList<TranscriptChunk> ReadRecent(CancellationToken cancellation)
    {
        lock (Gate)
        {
            PurgeExpired();
            if (!Directory.Exists(directory)) { _parsed.Clear(); return []; }
            var cutoff = _clock.GetUtcNow() - Retention;
            var result = new List<TranscriptChunk>();
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.json"))
            {
                cancellation.ThrowIfCancellationRequested();
                var path = file.FullName;
                if (!TryGetTimestamp(path, out _)) continue;
                try
                {
                    if (!_parsed.TryGetValue(path, out var entry) || entry.Written != file.LastWriteTimeUtc || entry.Length != file.Length)
                    {
                        var chunk = JsonSerializer.Deserialize<TranscriptChunk>(File.ReadAllText(path));
                        if (chunk is null || chunk.StartUtc <= cutoff) continue;
                        entry = (file.LastWriteTimeUtc, file.Length, chunk);
                        if (_parsed.Count < 8192 || _parsed.ContainsKey(path)) _parsed[path] = entry;
                    }
                    present.Add(path);
                    if (entry.Chunk.StartUtc > cutoff) result.Add(entry.Chunk);
                }
                catch (JsonException) { /* A corrupt entry is not evidence. */ }
                catch (FileNotFoundException) { /* Deleted while enumerating. */ }
            }
            foreach (var removed in _parsed.Keys.Where(key => !present.Contains(key)).ToArray()) _parsed.Remove(removed);
            return result.OrderBy(c => c.StartUtc).ToArray();
        }
    }

    private static bool TryGetTimestamp(string path, out long ticks)
    {
        ticks = 0;
        var name = Path.GetFileName(path);
        if (name.EndsWith(".tmp", StringComparison.Ordinal)) name = name[..^4];
        if (name.Length != 57 || !name.EndsWith(".json", StringComparison.Ordinal) || name[19] != '-') return false;
        return long.TryParse(name.AsSpan(0, 19), NumberStyles.None, CultureInfo.InvariantCulture, out ticks)
            && Guid.TryParseExact(name.AsSpan(20, 32), "N", out _);
    }
}
