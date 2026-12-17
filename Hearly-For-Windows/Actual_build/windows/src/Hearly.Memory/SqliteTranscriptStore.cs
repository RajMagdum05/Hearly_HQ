using System.IO;
using Hearly.Listen;
using Microsoft.Data.Sqlite;

namespace Hearly.Memory;

public enum TranscriptSource { App, Mic }

/// <summary>Text and capture metadata only. Audio samples never enter this store.</summary>
public sealed record TranscriptSegment(TranscriptChunk Chunk, Guid CaptureSessionId,
    TranscriptSource SourceKind = TranscriptSource.App, string? Language = null,
    bool GapBefore = false, bool Interrupted = false);

public sealed class SqliteTranscriptStore
{
    private static readonly Lazy<bool> SqliteInitialized = new(() =>
    {
        SQLitePCL.Batteries_V2.Init();
        return true;
    });

    public static readonly TimeSpan Retention = LocalTranscriptStore.Retention;
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearly", "Memory", "transcripts.db");

    private readonly string _connectionString;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();

    public SqliteTranscriptStore(string path, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _clock = clock ?? TimeProvider.System;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = 5
        }.ToString();

        _ = SqliteInitialized.Value;
        using var connection = Open();
        Execute(connection, "PRAGMA journal_mode=WAL;");
        using var transaction = connection.BeginTransaction();
        using var schema = connection.CreateCommand();
        schema.Transaction = transaction;
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS transcript_segment (
                row_id INTEGER PRIMARY KEY,
                id TEXT NOT NULL UNIQUE,
                session_id TEXT NOT NULL,
                source_kind TEXT NOT NULL CHECK(source_kind IN ('app', 'mic')),
                process_id INTEGER NOT NULL,
                process_started_ticks INTEGER NOT NULL,
                source_label TEXT NOT NULL,
                start_ticks INTEGER NOT NULL,
                end_ticks INTEGER NOT NULL CHECK(end_ticks >= start_ticks),
                expires_ticks INTEGER NOT NULL,
                text TEXT NOT NULL,
                language TEXT,
                gap_before INTEGER NOT NULL CHECK(gap_before IN (0, 1)),
                interrupted INTEGER NOT NULL CHECK(interrupted IN (0, 1))
            );
            CREATE TABLE IF NOT EXISTS transcript_meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS transcript_time ON transcript_segment(start_ticks);
            CREATE INDEX IF NOT EXISTS transcript_expiry ON transcript_segment(expires_ticks);
            CREATE INDEX IF NOT EXISTS transcript_session ON transcript_segment(session_id, start_ticks);
            CREATE VIRTUAL TABLE IF NOT EXISTS transcript_fts USING fts5(
                text, content='transcript_segment', content_rowid='row_id',
                tokenize='unicode61 remove_diacritics 2'
            );
            CREATE TRIGGER IF NOT EXISTS transcript_insert AFTER INSERT ON transcript_segment BEGIN
                INSERT INTO transcript_fts(rowid, text) VALUES (new.row_id, new.text);
            END;
            CREATE TRIGGER IF NOT EXISTS transcript_delete AFTER DELETE ON transcript_segment BEGIN
                INSERT INTO transcript_fts(transcript_fts, rowid, text) VALUES ('delete', old.row_id, old.text);
            END;
            CREATE TRIGGER IF NOT EXISTS transcript_update AFTER UPDATE ON transcript_segment BEGIN
                INSERT INTO transcript_fts(transcript_fts, rowid, text) VALUES ('delete', old.row_id, old.text);
                INSERT INTO transcript_fts(rowid, text) VALUES (new.row_id, new.text);
            END;
            """;
        schema.ExecuteNonQuery();
        using var updateLegacyExpiry = connection.CreateCommand();
        updateLegacyExpiry.Transaction = transaction;
        updateLegacyExpiry.CommandText = """
            UPDATE transcript_segment
            SET expires_ticks = start_ticks + $current
            WHERE expires_ticks = start_ticks + $previous;
            """;
        updateLegacyExpiry.Parameters.AddWithValue("$current", Retention.Ticks);
        updateLegacyExpiry.Parameters.AddWithValue("$previous", TimeSpan.FromHours(24).Ticks);
        updateLegacyExpiry.ExecuteNonQuery();
        transaction.Commit();
        PurgeExpired();
    }

    public bool Save(TranscriptSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var chunk = segment.Chunk;
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            if (string.IsNullOrWhiteSpace(chunk.Text) || chunk.StartUtc <= now - Retention ||
                chunk.EndUtc < chunk.StartUtc || chunk.EndUtc > now ||
                segment.CaptureSessionId == Guid.Empty || chunk.Id == Guid.Empty)
                return false;

            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO transcript_segment
                    (id, session_id, source_kind, process_id, process_started_ticks, source_label,
                     start_ticks, end_ticks, expires_ticks, text, language, gap_before, interrupted)
                SELECT $id, $session, $kind, $pid, $started, $label,
                       $start, $end, $expires, $text, $language, $gap, $interrupted
                WHERE $start > COALESCE(
                    (SELECT value FROM transcript_meta WHERE key='delete_before_ticks'), -1)
                ON CONFLICT(id) DO NOTHING;
                """;
            command.Parameters.AddWithValue("$id", chunk.Id.ToString("N"));
            command.Parameters.AddWithValue("$session", segment.CaptureSessionId.ToString("N"));
            command.Parameters.AddWithValue("$kind", segment.SourceKind == TranscriptSource.Mic ? "mic" : "app");
            command.Parameters.AddWithValue("$pid", chunk.Source.ProcessId);
            command.Parameters.AddWithValue("$started", chunk.Source.StartedUtc.ToUniversalTime().Ticks);
            command.Parameters.AddWithValue("$label", chunk.Source.Label);
            command.Parameters.AddWithValue("$start", chunk.StartUtc.UtcTicks);
            command.Parameters.AddWithValue("$end", chunk.EndUtc.UtcTicks);
            command.Parameters.AddWithValue("$expires", (chunk.StartUtc + Retention).UtcTicks);
            command.Parameters.AddWithValue("$text", chunk.Text);
            command.Parameters.AddWithValue("$language", (object?)segment.Language ?? DBNull.Value);
            command.Parameters.AddWithValue("$gap", segment.GapBefore ? 1 : 0);
            command.Parameters.AddWithValue("$interrupted", segment.Interrupted ? 1 : 0);
            return command.ExecuteNonQuery() == 1;
        }
    }

    public IReadOnlyList<TranscriptSegment> ReadRecent(Guid? sessionId = null, int limit = 1000) =>
        Read(null, sessionId, limit);

    /// <summary>Literal phrase lookup using FTS5. Query text never becomes SQL or FTS operators.</summary>
    public IReadOnlyList<TranscriptSegment> SearchText(string query, Guid? sessionId = null, int limit = 100)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (string.IsNullOrWhiteSpace(query)) return [];
        return Read("\"" + query.Trim().Replace("\"", "\"\"") + "\"", sessionId, limit);
    }

    private IReadOnlyList<TranscriptSegment> Read(string? phrase, Guid? sessionId, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 10000);
        lock (_gate)
        {
            PurgeExpired();
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT t.id, t.session_id, t.source_kind, t.process_id, t.process_started_ticks,
                       t.source_label, t.start_ticks, t.end_ticks, t.text, t.language, t.gap_before, t.interrupted
                FROM transcript_segment AS t
                """ + (phrase is null ? "\n" : "\nJOIN transcript_fts ON transcript_fts.rowid = t.row_id\n") +
                "WHERE t.expires_ticks > $now" +
                (sessionId.HasValue ? " AND session_id = $session" : "") +
                (phrase is null ? "" : " AND transcript_fts MATCH $phrase") +
                " ORDER BY t.start_ticks DESC, t.row_id DESC LIMIT $limit";
            command.Parameters.AddWithValue("$now", _clock.GetUtcNow().UtcTicks);
            command.Parameters.AddWithValue("$limit", limit);
            if (sessionId.HasValue) command.Parameters.AddWithValue("$session", sessionId.Value.ToString("N"));
            if (phrase is not null) command.Parameters.AddWithValue("$phrase", phrase);

            using var reader = command.ExecuteReader();
            var result = new List<TranscriptSegment>();
            while (reader.Read())
            {
                var source = new AudioSource(reader.GetInt32(3),
                    new DateTime(reader.GetInt64(4), DateTimeKind.Utc), reader.GetString(5));
                var chunk = new TranscriptChunk(Guid.ParseExact(reader.GetString(0), "N"), source,
                    new DateTimeOffset(reader.GetInt64(6), TimeSpan.Zero),
                    new DateTimeOffset(reader.GetInt64(7), TimeSpan.Zero), reader.GetString(8));
                result.Add(new TranscriptSegment(chunk, Guid.ParseExact(reader.GetString(1), "N"),
                    reader.GetString(2) == "mic" ? TranscriptSource.Mic : TranscriptSource.App,
                    reader.IsDBNull(9) ? null : reader.GetString(9), reader.GetBoolean(10), reader.GetBoolean(11)));
            }
            result.Reverse();
            return result;
        }
    }

    public int PurgeExpired() => Delete("DELETE FROM transcript_segment WHERE expires_ticks <= $now",
        _clock.GetUtcNow().UtcTicks);

    public int DeleteAll() => Delete("DELETE FROM transcript_segment", null, deleteAll: true);

    private int Delete(string sql, long? now, bool deleteAll = false)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            if (now.HasValue) command.Parameters.AddWithValue("$now", now.Value);
            int removed = command.ExecuteNonQuery();
            if (deleteAll)
            {
                // Block pending, already-captured STT results from recreating
                // history that the user just cleared, including after restart.
                command.CommandText = """
                    INSERT INTO transcript_meta(key, value) VALUES ('delete_before_ticks', $deletedAt)
                    ON CONFLICT(key) DO UPDATE SET value = MAX(value, excluded.value);
                    """;
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$deletedAt", _clock.GetUtcNow().UtcTicks);
                command.ExecuteNonQuery();
            }
            if (removed > 0)
            {
                // Merge FTS deletion records so obsolete terms do not remain searchable.
                command.CommandText = "INSERT INTO transcript_fts(transcript_fts) VALUES ('optimize');";
                command.Parameters.Clear();
                command.ExecuteNonQuery();
            }
            transaction.Commit();
            if (removed > 0 || deleteAll) Execute(connection, "PRAGMA wal_checkpoint(TRUNCATE);");
            return removed;
        }
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            Execute(connection, "PRAGMA foreign_keys=ON; PRAGMA secure_delete=ON;");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
