using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Hearly.App;
using Hearly.Audio;
using Hearly.Listen;

internal static class RoutedSttChecks
{
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(string fileName, IntPtr module, uint flags);

    private sealed record Passage(string Model, DateTimeOffset Start, DateTimeOffset End);

    // Accept one or more language/path pairs. Consecutive pairs share the same real worker.
    internal static async Task RunAsync(string[] args, bool soak, int? expectedProcess = null)
    {
        if (expectedProcess is null && (args.Length == 0 || args.Length % 2 != 0))
            throw new ArgumentException("Expected one or more <english|hindi|hinglish> <lecture.wav> pairs.");
        var inputs = new List<(string Model, string Path)>();
        for (int i = 0; i < args.Length; i += 2)
        {
            string model = args[i].ToLowerInvariant() switch
            {
                "english" => "Systran/faster-whisper-base",
                "hindi" or "hinglish" => "MSpider3/whisper-hindi2hinglish-swift-ct2",
                _ => throw new ArgumentException($"Unknown fixture language: {args[i]}")
            };
            string path = Path.GetFullPath(args[i + 1]);
            if (!File.Exists(path)) throw new FileNotFoundException("Missing lecture fixture", path);
            inputs.Add((model, path));
        }

        var directory = Directory.CreateTempSubdirectory("HearlyRoutedStt-");
        Console.WriteLine($"Isolated transcript directory: {directory.FullName}");
        // Observe creations even when an unexpected temporary audio file disappears before verification.
        var unexpected = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var watcher = new FileSystemWatcher(directory.FullName) { IncludeSubdirectories = true };
        watcher.Created += (_, e) =>
        {
            if (!e.FullPath.EndsWith(".json.tmp", StringComparison.OrdinalIgnoreCase) &&
                !e.FullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) unexpected.Enqueue(e.FullPath);
        };
        watcher.Error += (_, e) => unexpected.Enqueue(e.GetException().Message);
        watcher.EnableRaisingEvents = true;
        try
        {
            using var self = Process.GetCurrentProcess();
            var source = AudioSource.FromProcess(self);
            using var player = expectedProcess.HasValue ? Process.GetProcessById(expectedProcess.Value) : null;
            if (player != null)
            {
                var selector = new PlaybackSourceSelector();
                var scan = Stopwatch.StartNew();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                while (true)
                {
                    var selected = selector.Select(AudioSessionDiscovery.Scan(), null, scan.Elapsed);
                    if (selected?.ProcessId == player.Id)
                    {
                        source = selected;
                        Console.WriteLine($"Automatic detection selected {source.Label} after {scan.Elapsed.TotalSeconds:F2}s.");
                        break;
                    }
                    await Task.Delay(250, timeout.Token);
                }
            }
            var store = new LocalTranscriptStore(directory.FullName);
            var passages = new List<Passage>();
            var timer = Stopwatch.StartNew();
            var startCpu = self.TotalProcessorTime;
            await using var pipeline = new BackgroundTranscriptPipeline(() => new FasterWhisperTranscriber(), store);
            var monitor = new SessionAudioMonitor(source, onChunk: pipeline.Enqueue, detectSpeech: true);
            try
            {
                using var readyTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                while (!monitor.ReadSnapshot().Started || monitor.ReadSpeechSnapshot() is not { Ready: true })
                {
                    if (monitor.Completion.IsCompleted) await monitor.Completion;
                    await Task.Delay(25, readyTimeout.Token);
                }
                if (player != null)
                {
                    var start = DateTimeOffset.UtcNow;
                    while (!player.HasExited && timer.Elapsed < TimeSpan.FromMinutes(15))
                    {
                        await Task.Delay(10000);
                        Console.WriteLine($"{timer.Elapsed.TotalSeconds:F0}s: {monitor.ReadSpeechSnapshot()?.ProducedChunks} chunks, {pipeline.Processed} processed, {pipeline.Failed} failed, {pipeline.Dropped} dropped, {pipeline.Saved} saved.");
                    }
                    passages.Add(new("Systran/faster-whisper-base", start, DateTimeOffset.UtcNow));
                }
                TimeSpan played = TimeSpan.Zero;
                for (int i = 0; i < inputs.Count || (soak && played < TimeSpan.FromMinutes(10)); i++)
                {
                    var input = inputs[i % inputs.Count];
                    var start = DateTimeOffset.UtcNow;
                    // Sync playback through Windows' current render endpoint. Read only the supplied fixture.
                    if (!await Task.Run(() => PlaySound(input.Path, IntPtr.Zero, 0x20000 | 0x2)))
                        throw new InvalidOperationException($"Playback failed for {input.Path}.");
                    passages.Add(new(input.Model, start, DateTimeOffset.UtcNow));
                    played += passages[^1].End - start;
                    Console.WriteLine($"Played {Path.GetFileName(input.Path)}. Total playback {played.TotalSeconds:F1}s. Completed {pipeline.Processed}, failed {pipeline.Failed}.");

                    await Task.Delay(1500);
                }
            }
            finally { await monitor.StopAsync(); }
            var speech = monitor.ReadSpeechSnapshot()!.Value;
            if (speech.ProducedChunks == 0) throw new InvalidOperationException("No VAD speech chunks.");
            using var drainTimeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            while (pipeline.Processed + pipeline.Dropped < speech.ProducedChunks)
                await Task.Delay(50, drainTimeout.Token);

            var rows = new LocalTranscriptStore(directory.FullName).ReadRecent();
            var lags = new List<double>();
            foreach (var row in rows)
            {
                var path = Path.Combine(directory.FullName, $"{row.StartUtc.UtcTicks:D19}-{row.Id:N}.json");
                lags.Add((File.GetLastWriteTimeUtc(path) - row.EndUtc.UtcDateTime).TotalSeconds);
                Console.WriteLine($"{row.StartUtc:O}..{row.EndUtc:O} | {row.Language} ({row.Confidence:F2}) | {row.Model} | {row.Text}");
            }
            double cpu = (self.TotalProcessorTime - startCpu).TotalSeconds / timer.Elapsed.TotalSeconds;
            Console.WriteLine($"Capture host CPU {cpu:F2} cores, peak working set {self.PeakWorkingSet64 / 1048576.0:F1} MiB (excludes the inference subprocess).");
            if (lags.Count > 0)
            {
                lags.Sort();
                Console.WriteLine($"Capture-to-file lag p90={lags[(int)Math.Ceiling(.9 * lags.Count) - 1]:F2}s, max={lags[^1]:F2}s.");
            }
            Console.WriteLine($"Chunks {speech.ProducedChunks}, processed {pipeline.Processed}, failed {pipeline.Failed}, dropped {pipeline.Dropped}, stored segments {rows.Count}.");
            Console.WriteLine($"Dropped packets {speech.DroppedPackets}, unexpected files {string.Join(", ", unexpected)}, wrong sources {rows.Count(r => r.Source != source)}.");
            if (speech.DroppedPackets != 0 || pipeline.Failed != 0 || pipeline.Dropped != 0 || rows.Count == 0 ||
                rows.Any(r => r.Source != source || string.IsNullOrWhiteSpace(r.Text) || r.EndUtc < r.StartUtc) ||
                unexpected.Count != 0 || directory.GetFiles().Any(f => f.Extension != ".json"))
                throw new InvalidOperationException("Capture, transcription or text-only persistence failed.");
            foreach (var passage in passages)
            {
                var evidence = rows.Where(r => r.StartUtc < passage.End && r.EndUtc > passage.Start).ToArray();
                if (evidence.Length == 0 || evidence.Any(r => r.Model != passage.Model))
                    throw new InvalidOperationException($"Missing or incorrectly routed speech in {passage.Start:O}..{passage.End:O}.");
            }
            if (player != null && (rows[^1].EndUtc - rows[0].StartUtc < TimeSpan.FromMinutes(10) ||
                rows.Zip(rows.Skip(1)).Any(pair => pair.Second.StartUtc - pair.First.EndUtc > TimeSpan.FromSeconds(10))))
                throw new InvalidOperationException("Less than ten minutes of coverage or a gap longer than ten seconds.");
            Console.WriteLine($"PASS: {passages.Count} passage(s) routed and persisted using real loopback. Review printed words against the lecture reference.");
        }
        finally
        {
            watcher.EnableRaisingEvents = false;
            directory.Delete(recursive: true);
        }
    }
}
