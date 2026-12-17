using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using Hearly.App;
using Hearly.Audio;
using Hearly.Listen;

/// <summary>The production chain as the app wires it: scan -> source selector -> loopback monitor with VAD -> bounded queue ->
/// language ID + routed STT -> text-only store. Plays labelled passages from a separate probe process.</summary>
internal static class LiveRun
{
    private static readonly string[] AudioExt = [".wav", ".mp3", ".opus", ".ogg", ".flac", ".m4a", ".aac", ".pcm", ".raw", ".wma", ".webm"];

    // args: [--gap s] [--route auto|english|hindi] [--store dir] <en|hi>:<path>...   (en = expected English model, hi = expected Hindi/Hinglish model)
    internal static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        double gap = 5; var route = SpeechRoute.Automatic; string? storeDir = null; var items = new List<(string Expect, string Path)>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--gap") gap = double.Parse(args[++i]);
            else if (args[i] == "--route") route = args[++i] switch { "english" => SpeechRoute.English, "hindi" => SpeechRoute.HindiHinglish, _ => SpeechRoute.Automatic };
            else if (args[i] == "--store") storeDir = args[++i];
            else { int c = args[i].IndexOf(':'); items.Add((args[i][..c], args[i][(c + 1)..])); }
        }
        bool keepStore = storeDir is not null;
        storeDir ??= Directory.CreateTempSubdirectory("HearlyLive-").FullName;
        Directory.CreateDirectory(storeDir);
        const double lead = 3;
        var durations = items.Select(i => (new FileInfo(i.Path).Length - 44) / 32000.0).ToArray();

        // Watch every place raw audio could land.
        var leaks = new ConcurrentQueue<string>();
        var watchers = new List<FileSystemWatcher>();
        foreach (var root in new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearly"), storeDir })
        {
            if (!Directory.Exists(root)) continue;
            var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite };
            FileSystemEventHandler on = (_, e) =>
            {
                var ext = Path.GetExtension(e.FullPath).ToLowerInvariant();
                if (AudioExt.Contains(ext) && !e.FullPath.Contains("\\claude\\", StringComparison.OrdinalIgnoreCase) && !e.FullPath.Contains("CRX_INSTALL", StringComparison.OrdinalIgnoreCase) && !e.FullPath.Contains("scoped_dir", StringComparison.OrdinalIgnoreCase))
                    leaks.Enqueue(e.FullPath);
            };
            w.Created += on; w.Changed += on; w.Renamed += (_, e) => on(null!, e); w.EnableRaisingEvents = true; watchers.Add(w);
        }

        var store = new LocalTranscriptStore(storeDir);
        using var inner = new FasterWhisperTranscriber { Route = route };
        var callLog = new ConcurrentQueue<string>();
        var stt = new LoggingTranscriber(inner, callLog);
        await using var pipeline = new BackgroundTranscriptPipeline(stt, store);
        using var sampler = new ResourceSampler(TimeSpan.FromSeconds(1));
        var selector = new PlaybackSourceSelector();
        var clock = Stopwatch.StartNew();
        SessionAudioMonitor? monitor = null;
        int produced = 0;
        var queueDepth = new List<int>();

        // Canary: a fixed single-thread workload standing in for "another app". Its throughput should not change while Hearly works.
        var canary = new ConcurrentQueue<(double T, double Rate)>(); var canaryStop = new CancellationTokenSource();
        var canaryTask = Task.Run(() =>
        {
            var sw = Stopwatch.StartNew(); double x = 0; long n = 0; double last = 0;
            while (!canaryStop.IsCancellationRequested)
            {
                for (int i = 0; i < 200000; i++) x += Math.Sqrt(i) * 1.0000001;
                n += 200000;
                if (sw.Elapsed.TotalSeconds - last >= 1) { canary.Enqueue((sw.Elapsed.TotalSeconds, n / (sw.Elapsed.TotalSeconds - last) / 1e6)); n = 0; last = sw.Elapsed.TotalSeconds; }
            }
            GC.KeepAlive(x);
        });
        Console.WriteLine("Baseline (8 s, nothing playing)...");
        await Task.Delay(8000);
        double baseline = canary.Select(c => c.Rate).DefaultIfEmpty(0).Average();
        double loadStartT = 8.5;

        var playStart = DateTimeOffset.UtcNow;
        using var probe = Probe.Start("default", lead, gap, items.Select((it, i) => $"{it.Expect}{i}={it.Path}"));
        double? detectedAt = null, monitorOpenedAt = null;
        while (!probe.HasExited)
        {
            var sources = await Task.Run(() => AudioSessionDiscovery.Scan());
            var eligible = sources.Where(s => s.Source.ProcessId == probe.Id).ToArray();
            if (detectedAt is null && eligible.Any(s => s.HasSignal)) detectedAt = (DateTimeOffset.UtcNow - playStart).TotalSeconds;
            var selected = selector.Select(eligible, null, clock.Elapsed);
            if (selected is not null && monitor is null)
            {
                monitor = new SessionAudioMonitor(selected, detectSpeech: true, onChunk: c =>
                {
                    Interlocked.Increment(ref produced);
                    pipeline.Enqueue(c);
                });
                monitorOpenedAt = (DateTimeOffset.UtcNow - playStart).TotalSeconds;
            }
            queueDepth.Add(produced - pipeline.Processed - pipeline.Dropped);
            await Task.Delay(250);
        }
        // Let the final speech span close, then drain the STT queue.
        await Task.Delay(2500);
        if (monitor is not null) { try { await monitor.StopAsync(); } catch (InvalidOperationException) { } }
        var drain = Stopwatch.StartNew();
        while (pipeline.Processed + pipeline.Dropped < produced && drain.Elapsed < TimeSpan.FromMinutes(20)) await Task.Delay(100);
        double drainSeconds = drain.Elapsed.TotalSeconds;
        double loadRate = canary.Where(c => c.T >= loadStartT).Select(c => c.Rate).DefaultIfEmpty(0).Average();
        canaryStop.Cancel(); await canaryTask;
        string resources = sampler.Summary();
        foreach (var w in watchers) w.EnableRaisingEvents = false;

        var rows = new LocalTranscriptStore(storeDir).ReadRecent();
        Console.WriteLine("\nSTT calls (chunk length, wall time, result):");
        foreach (var line in callLog) Console.WriteLine("   " + line);
        Console.WriteLine($"\nProbe app detected {detectedAt:F2}s after playback start; capture opened {monitorOpenedAt:F2}s. Chunks produced {produced}, processed {pipeline.Processed}, failed {pipeline.Failed}, dropped {pipeline.Dropped}, saved rows {rows.Count}. Drain after playback {drainSeconds:F1}s.");
        double offset = lead;
        var passages = new List<(string Expect, string Path, DateTimeOffset S, DateTimeOffset E)>();
        for (int i = 0; i < items.Count; i++)
        {
            passages.Add((items[i].Expect, items[i].Path, playStart.AddSeconds(offset), playStart.AddSeconds(offset + durations[i])));
            offset += durations[i] + gap;
        }
        int bad = 0;
        foreach (var p in passages)
        {
            var mine = rows.Where(r => r.StartUtc < p.E.AddSeconds(1) && r.EndUtc > p.S.AddSeconds(1)).ToArray();
            string want = p.Expect == "en" ? "Systran/faster-whisper-base" : "MSpider3/whisper-hindi2hinglish-swift-ct2";
            bool ok = mine.Length > 0 && mine.All(r => r.Model == want);
            if (!ok) bad++;
            Console.WriteLine($"\n== {Path.GetFileName(p.Path)} (expect {p.Expect}) {(ok ? "ROUTED OK" : "ROUTING PROBLEM")}: {mine.Length} rows, languages [{string.Join(",", mine.Select(r => $"{r.Language}:{r.Confidence:F2}"))}]");
            Console.WriteLine("   " + string.Join(" ", mine.Select(r => r.Text)));
        }
        var lags = rows.Select(r => (File.GetLastWriteTimeUtc(Directory.GetFiles(storeDir, $"*{r.Id:N}.json").First()) - r.EndUtc.UtcDateTime).TotalSeconds).OrderBy(x => x).ToArray();
        if (lags.Length > 0) Console.WriteLine($"\nTranscript delay (end of speech -> text saved): median {lags[lags.Length / 2]:F1}s, p90 {lags[(int)Math.Ceiling(.9 * lags.Length) - 1]:F1}s, max {lags[^1]:F1}s");
        Console.WriteLine($"Queue depth during playback: max {queueDepth.DefaultIfEmpty(0).Max()} (bounded at 8), final {Math.Max(0, produced - pipeline.Processed - pipeline.Dropped)}");
        Console.WriteLine($"Canary app throughput: baseline {baseline:F2} Miter/s, with Hearly working {loadRate:F2} Miter/s ({(baseline > 0 ? 100 * (loadRate / baseline - 1) : 0):+0.0;-0.0}%)");
        Console.WriteLine(resources);
        var stray = Directory.GetFiles(storeDir).Where(f => !f.EndsWith(".json")).ToArray();
        Console.WriteLine($"Files in transcript folder: {Directory.GetFiles(storeDir).Length} (non-json: {stray.Length}); audio-like files created in watched folders: {leaks.Count}{(leaks.IsEmpty ? "" : " -> " + string.Join("; ", leaks.Distinct().Take(5)))}");
        Probe.Cleanup();
        bool pass = bad == 0 && pipeline.Failed == 0 && pipeline.Dropped == 0 && leaks.IsEmpty && stray.Length == 0 && rows.Count > 0;
        Console.WriteLine(pass ? "\nLIVE: PASS" : "\nLIVE: FAIL");
        if (!keepStore) Directory.Delete(storeDir, true);
        return pass ? 0 : 1;
    }
}

internal sealed class LoggingTranscriber(FasterWhisperTranscriber inner, ConcurrentQueue<string> log) : IRoutedTranscriber
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    public async Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token)
    {
        double seconds = pcm.Length / 32000.0, at = _clock.Elapsed.TotalSeconds; var sw = Stopwatch.StartNew();
        try
        {
            var r = await inner.TranscribeRoutedAsync(pcm, token);
            log.Enqueue($"t={at:F0}s chunk {seconds:F1}s -> {sw.Elapsed.TotalSeconds:F1}s (RTF {sw.Elapsed.TotalSeconds / seconds:F2}) lang={r.Language}:{r.Confidence:F2} model={r.Model.Split('/')[^1]} segments={r.Segments.Length}");
            return r;
        }
        catch (Exception e) { log.Enqueue($"t={at:F0}s chunk {seconds:F1}s -> {sw.Elapsed.TotalSeconds:F1}s ERROR {e.Message}"); throw; }
    }
    public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default) => inner.TranscribeAsync(pcm, cancellationToken);
}
