using System.IO;
using Hearly.Listen;
using Hearly.Memory;
using Microsoft.Data.Sqlite;

static void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException("FAIL: " + label);
    Console.WriteLine("PASS: " + label);
}

var folder = Path.Combine(Path.GetTempPath(), "HearlyMemoryTests-" + Guid.NewGuid().ToString("N"));
var path = Path.Combine(folder, "transcripts.db");
var clock = new TestClock(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
var initial = clock.Now;
var session = Guid.NewGuid();
var secondSession = Guid.NewGuid();
var chrome = new AudioSource(101, initial.UtcDateTime.AddHours(-1), "Chrome");
var microphone = new AudioSource(102, initial.UtcDateTime.AddHours(-1), "Microphone");
var phrase = new TranscriptSegment(new TranscriptChunk(Guid.NewGuid(), chrome,
    initial.AddMinutes(-1), initial.AddSeconds(-50), "Binary search halves the search space."),
    session, Language: "en");
var multilingual = new TranscriptSegment(new TranscriptChunk(Guid.NewGuid(), chrome,
    initial.AddSeconds(-40), initial.AddSeconds(-30), "यह बाइनरी सर्च का उदाहरण है"),
    session, Language: "hi", GapBefore: true, Interrupted: true);
var question = new TranscriptSegment(new TranscriptChunk(Guid.NewGuid(), microphone,
    initial.AddSeconds(-20), initial.AddSeconds(-10), "What is binary search?"),
    secondSession, TranscriptSource.Mic, "en");

try
{
    var store = new SqliteTranscriptStore(path, clock);
    Check(store.Save(phrase) && store.Save(multilingual) && store.Save(question), "Three local text segments inserted");
    Check(!store.Save(phrase), "Duplicate segment ID does not create a duplicate row");
    Check(store.ReadRecent().SequenceEqual([phrase, multilingual, question]), "Text and capture metadata round-trip in chronological order");
    Check(store.ReadRecent(session).SequenceEqual([phrase, multilingual]), "Session filtering preserves source separation");
    Check(store.SearchText("binary search").SequenceEqual([phrase, question]), "FTS5 finds matching English phrases");
    Check(store.SearchText("बाइनरी सर्च").SequenceEqual([multilingual]), "FTS5 finds Hindi phrase");
    Check(store.SearchText("binary search", secondSession).SequenceEqual([question]), "Search is scoped to a capture session");
    Check(store.SearchText("\" OR * --").Count == 0 && store.ReadRecent().Count == 3, "Punctuation and FTS syntax are treated literally");

    var reopened = new SqliteTranscriptStore(path, clock);
    Check(reopened.ReadRecent().Count == 3 && reopened.SearchText("binary search").Count == 2, "Database and index survive reopening");
    using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
    {
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT expires_ticks - start_ticks FROM transcript_segment WHERE id=$id";
        command.Parameters.AddWithValue("$id", phrase.Chunk.Id.ToString("N"));
        Check((long)command.ExecuteScalar()! == TimeSpan.FromHours(48).Ticks, "Physical row expiry is exactly 48 hours from capture");
        command.CommandText = "SELECT count(*) FROM pragma_table_info('transcript_segment') WHERE lower(type)='blob'";
        command.Parameters.Clear();
        Check((long)command.ExecuteScalar()! == 0, "Database schema has no audio BLOB column");
    }

    using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
    {
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE transcript_segment SET expires_ticks = start_ticks + $previous";
        command.Parameters.AddWithValue("$previous", TimeSpan.FromHours(24).Ticks);
        command.ExecuteNonQuery();
    }
    clock.Now = initial.AddHours(25);
    reopened = new SqliteTranscriptStore(path, clock);
    Check(reopened.ReadRecent().Count == 3 && reopened.SearchText("binary search").Count == 2,
        "Upgrade extends existing 24-hour rows before startup purge and preserves full-text search");

    clock.Now = phrase.Chunk.StartUtc.AddHours(48).AddTicks(-1);
    Check(reopened.SearchText("binary search").Count == 2, "Transcript searchable immediately before expiry");
    clock.Now = clock.Now.AddTicks(1);
    Check(reopened.PurgeExpired() == 1 && reopened.SearchText("binary search").SequenceEqual([question]), "Expired row and FTS entry are removed at boundary");
    Check(!reopened.Save(phrase), "Late duplicate cannot recreate an expired transcript");
    Check(reopened.DeleteAll() == 2 && reopened.ReadRecent().Count == 0 &&
        reopened.SearchText("binary search").Count == 0 && reopened.SearchText("बाइनरी सर्च").Count == 0,
        "Delete all clears both rows and the full-text index");
    var afterClear = new SqliteTranscriptStore(path, clock);
    Check(!afterClear.Save(question), "An in-flight pre-clear transcript cannot recreate deleted history after restart");
    clock.Now = clock.Now.AddSeconds(2);
    var fresh = question with { Chunk = question.Chunk with
    {
        Id = Guid.NewGuid(), StartUtc = clock.Now.AddSeconds(-1), EndUtc = clock.Now
    }};
    Check(afterClear.Save(fresh) && afterClear.ReadRecent().SequenceEqual([fresh]),
        "Newly captured speech can be stored after clearing history");
    Check(Directory.GetFiles(folder).All(f => Path.GetExtension(f) is ".db" or ".db-wal" or ".db-shm"),
        "Only SQLite storage files are produced");
    Console.WriteLine("All SQLite transcript checks passed.");
}
finally
{
    if (Directory.Exists(folder))
    {
        foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
        Directory.Delete(folder);
    }
}

sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now = now;
    public override DateTimeOffset GetUtcNow() => Now;
}
