using System.Diagnostics;
using System.IO;
using Hearly.Listen;

internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Controlled-clock checks of the 24 h transcript retention, using the real store and real files.</summary>
internal static class Expiry
{
    private static int _fail;
    private static void Check(bool ok, string name) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}: {name}"); if (!ok) _fail++; }

    private static TranscriptChunk Chunk(DateTimeOffset start, string text, AudioSource src) =>
        new(Guid.NewGuid(), src, start, start.AddSeconds(5), text)
        { Language = "hi", Model = "MSpider3/whisper-hindi2hinglish-swift-ct2", Confidence = 0.93, CaptureSessionId = Guid.NewGuid() };

    internal static int Run()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var dir = Directory.CreateTempSubdirectory("HearlyExpiry-").FullName;
        var t0 = new DateTimeOffset(2030, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var clock = new TestClock(t0.AddSeconds(10));
        var src = new AudioSource(1234, DateTime.UtcNow, "lecture-app  (1234)");
        try
        {
            var store = new LocalTranscriptStore(dir, clock);
            var a = Chunk(t0, "alpha lecture sentence", src);
            var b = Chunk(t0.AddHours(1), "beta जो हिंदी वाक्य है", src);
            clock.Now = t0.AddHours(1).AddSeconds(10);
            Check(store.Save(a) && store.Save(b), "two transcripts saved as text files");
            var files = Directory.GetFiles(dir);
            Check(files.Length == 2 && files.All(f => f.EndsWith(".json")), $"directory holds only 2 .json files ({string.Join(", ", files.Select(Path.GetExtension).Distinct())})");
            Console.WriteLine("   sample file content: " + File.ReadAllText(files[0])[..Math.Min(400, File.ReadAllText(files[0]).Length)]);
            Check(files.All(f => !File.ReadAllText(f).Contains("Pcm", StringComparison.OrdinalIgnoreCase)), "stored JSON has no audio field");

            clock.Now = t0.AddHours(24).AddSeconds(-1);
            Check(store.ReadRecent().Count == 2, "23:59:59 after capture of A: both still readable");
            clock.Now = t0.AddHours(24).AddTicks(-1);
            Check(store.ReadRecent().Count == 2, "1 tick before the 24 h boundary: A still readable");
            clock.Now = t0.AddHours(24);
            var atBoundary = store.ReadRecent();
            Check(atBoundary.Count == 1 && atBoundary[0].Text.StartsWith("beta"), "exactly 24:00:00 after capture of A: A expired, B kept");
            Check(Directory.GetFiles(dir, "*.json").Length == 1, "A's file physically deleted from disk");

            // Restart: new store instance (and a separate process) must not resurrect or expose expired data.
            clock.Now = t0.AddHours(25).AddSeconds(-1);
            var restarted = new LocalTranscriptStore(dir, clock);
            Check(restarted.ReadRecent().Count == 1, "after restart (new store), B still readable at its 24:59:59");
            clock.Now = t0.AddHours(25);
            // separate OS process reading the same folder with the same fixed instant
            var psi = new ProcessStartInfo(Environment.ProcessPath!, $"--expiry-reader \"{dir}\" {clock.Now.UtcTicks}")
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)!)
            {
                var o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit();
                Check(o == "readable=0 files=0", $"separate process at B's 24:00:00 sees nothing and purges ('{o}')");
            }
            Check(Directory.GetFiles(dir).Length == 0, "folder is empty after both expired");

            // A transcript older than 24 h at save time is refused.
            Check(!restarted.Save(Chunk(t0, "stale", src)), "late save of an already-expired transcript is refused");
            // Startup purge without any read.
            var c = Chunk(clock.Now.AddMinutes(-1), "gamma", src); restarted.Save(c);
            clock.Now = clock.Now.AddHours(24).AddMinutes(1);
            var startup = new LocalTranscriptStore(dir, clock);
            Check(startup.PurgeExpired() == 1 && Directory.GetFiles(dir).Length == 0, "PurgeExpired at startup removes expired file without a read");
            // Delete all
            clock.Now = t0.AddDays(5);
            var d = Chunk(clock.Now.AddMinutes(-1), "delta", src); startup.Save(d);
            startup.DeleteAll();
            Check(startup.ReadRecent().Count == 0 && !startup.Save(Chunk(clock.Now.AddSeconds(-30), "late", src)), "Delete all clears history and blocks in-flight results");
        }
        finally { Directory.Delete(dir, true); }
        Console.WriteLine(_fail == 0 ? "EXPIRY: ALL PASS" : $"EXPIRY: {_fail} FAILED");
        return _fail == 0 ? 0 : 1;
    }

    internal static int Reader(string dir, long ticks)
    {
        var store = new LocalTranscriptStore(dir, new TestClock(new DateTimeOffset(ticks, TimeSpan.Zero)));
        int readable = store.ReadRecent().Count;
        Console.WriteLine($"readable={readable} files={Directory.GetFiles(dir, "*.json*").Length}");
        return 0;
    }
}
