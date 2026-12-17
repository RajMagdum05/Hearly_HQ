using System.Buffers.Binary;
using System.IO;
using Hearly.App;
using Hearly.Audio;
using Hearly.Listen;
using Hearly.Listen.Vad;

internal static class BackgroundTranscriptChecks
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FixtureProvider : IRoutedTranscriber
    {
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken token = default) => throw new NotSupportedException();
        public Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token)
        {
            if (pcm.IsEmpty || BinaryPrimitives.ReadInt16LittleEndian(pcm.Span) != 1000)
                throw new InvalidOperationException("Invalid converted audio");
            return Task.FromResult(new RoutedTranscript("en", .92, "Systran/faster-whisper-base",
                [new SpeechSegment(0, 1, "Example lecture transcript")]));
        }
    }

    private sealed class OwnedFixtureProvider : IRoutedTranscriber, IDisposable
    {
        public bool Disposed { get; private set; }
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken token = default) => throw new NotSupportedException();
        public Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token)
        {
            if (pcm.Length != 32000 || BinaryPrimitives.ReadInt16LittleEndian(pcm.Span) != 1000)
                throw new InvalidOperationException("Unexpected speech chunk");
            return Task.FromResult(new RoutedTranscript("hi", .87, "MSpider3/whisper-hindi2hinglish-swift-ct2",
                [new SpeechSegment(-.1, .5, "Example window"), new SpeechSegment(.4, 1.2, "window moves")]));
        }
        public void Dispose() => Disposed = true;
    }

    private sealed class NonSpeechProvider : IRoutedTranscriber
    {
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken token = default)
            => throw new NotSupportedException();

        public Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token) =>
            Task.FromResult(new RoutedTranscript("en", 0, "fixture", []));
    }

    private sealed class BusyProvider : IRoutedTranscriber
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken token = default)
            => throw new NotSupportedException();

        public async Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token)
        {
            if (pcm.Span[0] == 1) throw new LanguageRejectedException("Uncertain spoken language");
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("Unexpected completion");
        }
    }

    internal static async Task RunAsync()
    {
        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        var directory = Path.Combine(Path.GetTempPath(), "Hearly-transcript-test-" + Guid.NewGuid().ToString("N"));
        var clock = new Clock(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        var store = new LocalTranscriptStore(directory, clock);
        var source = new AudioSource(501, clock.Now.UtcDateTime, "Fixture playback");
        try
        {
            var busy = new BusyProvider();
            var pendingAudio = Enumerable.Range(1, 11).Select(i =>
                new PlaybackChunk(source, clock.Now.AddSeconds(-1), clock.Now, [(byte)i, 0])).ToArray();
            await using (var limited = new BackgroundTranscriptPipeline(busy, store))
            {
                limited.Enqueue(pendingAudio[0]);
                limited.Enqueue(pendingAudio[1]);
                await busy.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Check(limited.Failed == 1 && pendingAudio[0].Pcm.All(b => b == 0) &&
                      limited.LastFailure?.Contains("Uncertain") == true,
                    "Uncertain speech is flagged and its audio cleared immediately");
                foreach (var waiting in pendingAudio.Skip(2)) limited.Enqueue(waiting);
                Check(limited.Dropped == 1 && pendingAudio[^1].Pcm.All(b => b == 0),
                    "Bounded queue clears dropped speech immediately");
            }
            Check(pendingAudio.All(c => c.Pcm.All(b => b == 0)) && store.ReadRecent().Count == 0,
                "Shutdown clears queued and in-flight audio without creating files");
            PlaybackChunk? audio = null;
            using var buffer = new PlaybackChunkBuffer(source, c => audio = c, clock);
            var stereo = new byte[44100 * 4];
            buffer.Append(stereo);
            buffer.Flush();
            Check(audio is null, "Silent playback does not create a transcription chunk");
            for (int i = 0; i < stereo.Length; i += 2)
                BinaryPrimitives.WriteInt16LittleEndian(stereo.AsSpan(i), 1000);
            clock.Now = clock.Now.AddSeconds(1);
            buffer.Append(stereo, discontinuity: true);
            buffer.Flush();
            Check(audio is not null && audio.Pcm.Length == 32000, "Loopback converts one second of stereo into 16 kHz mono");
            var appId = "fixture-app";
            var session = Guid.NewGuid();
            await using (var empty = new BackgroundTranscriptPipeline(new NonSpeechProvider(), store, appId))
            {
                empty.Enqueue(audio! with { Pcm = audio.Pcm.ToArray(), CaptureSessionId = session });
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (empty.Processed == 0) await Task.Delay(10, timeout.Token);
                Check(empty.LatestSaved is null && store.ReadRecent().Count == 0,
                    "Non-speech playback with no transcript never authorizes screen capture");
            }
            await using (var pipeline = new BackgroundTranscriptPipeline(new FixtureProvider(), store, appId))
            {
                pipeline.Enqueue(audio! with { CaptureSessionId = session });
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (pipeline.Saved == 0 && pipeline.Failed == 0)
                    await Task.Delay(10, timeout.Token);
                Check(pipeline.Saved == 1, "Background worker stores actual returned text");
                var receipt = pipeline.LatestSaved ?? throw new InvalidOperationException("Missing saved transcript.");
                var tick = receipt.SavedAtTick;
                Check(receipt.AllowsScreen(session, appId, clock.Now, tick) &&
                    store.ReadRecent().Single().Id == receipt.Row.Id,
                    "Only a saved transcript authorizes automatic screen capture");
                Check(!receipt.AllowsScreen(Guid.NewGuid(), appId, clock.Now, tick) &&
                    !receipt.AllowsScreen(session, "another-app", clock.Now, tick),
                    "Another app or source session cannot use the saved transcript");
                Check(!receipt.AllowsScreen(session, appId, clock.Now, tick + 3000) &&
                    !receipt.AllowsScreen(session, appId, clock.Now.AddSeconds(11), tick),
                    "A stale transcript or elapsed capture window cannot authorize screen capture");
                var activeSpeech = new SpeechActivitySnapshot(true, true, 2, 1, 0, 1, 1000)
                    { LastAnalyzedTick = tick + 3000 };
                Check(receipt.CanSampleOngoingSpeech(session, appId, activeSpeech, tick + 3500) &&
                    !receipt.CanSampleOngoingSpeech(session, appId, activeSpeech, tick + 5000) &&
                    !receipt.CanSampleOngoingSpeech(session, appId, activeSpeech with { InSpeech = false }, tick + 3500),
                    "Only fresh speech after a saved transcript can stage additional lecture screenshots");
            }
            Check(audio!.Pcm.All(b => b == 0), "Transcription clears raw PCM");
            Check(Directory.GetFiles(directory).All(p => p.EndsWith(".json")), "Storage contains only transcript JSON files");
            var reopened = new LocalTranscriptStore(directory, clock);
            Check(reopened.ReadRecent().Single().Text == "Example lecture transcript", "Transcript persists across store reopen");
            var row = reopened.ReadRecent().Single();
            Check(row.ExpiresUtc == row.StartUtc.AddHours(48), "Transcript metadata reports expiry 48 hours from capture");
            var path = Directory.GetFiles(directory, "*.json").Single();
            var legacyJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            legacyJson["ExpiresUtc"] = row.StartUtc.AddHours(24);
            File.WriteAllText(path, legacyJson.ToJsonString());
            clock.Now = row.StartUtc.AddHours(25);
            Check(new LocalTranscriptStore(directory, clock).ReadRecent().Single().ExpiresUtc == row.StartUtc.AddHours(48),
                "Existing JSON stays available past its previous 24-hour expiry after reopening");
            clock.Now = row.StartUtc.AddHours(48).AddTicks(-1);
            Check(reopened.ReadRecent().Count == 1, "Transcript remains available until the 48-hour boundary");
            clock.Now = clock.Now.AddTicks(1);
            Check(reopened.ReadRecent().Count == 0 && Directory.GetFiles(directory).Length == 0,
                "Transcript expires and its file is deleted at 48 hours");
            Check(!reopened.Save(new TranscriptChunk(Guid.NewGuid(), source, audio.StartUtc, audio.EndUtc, "Expired")),
                "Late transcription cannot recreate expired memory");
            clock.Now = clock.Now.AddSeconds(1);
            var pending = new TranscriptChunk(Guid.NewGuid(), source, clock.Now, clock.Now, "Pending");
            Check(reopened.Save(pending) && reopened.DeleteAll() == 1, "Delete all removes stored transcripts");
            var afterClear = new LocalTranscriptStore(directory, clock);
            Check(!afterClear.Save(pending) && afterClear.ReadRecent().Count == 0,
                "Previously captured audio cannot restore deleted history after restart");
            var provider = new OwnedFixtureProvider();
            int creations = 0;
            PlaybackChunk? produced = null;
            clock.Now = DateTimeOffset.UtcNow.AddSeconds(10);
            var speechStore = new LocalTranscriptStore(Path.Combine(directory, "speech"), clock);
            await using (var actualPipeline = new BackgroundTranscriptPipeline(() =>
            {
                Interlocked.Increment(ref creations);
                return provider;
            }, speechStore))
            {
                Check(creations == 0, "Local provider is lazy until speech arrives");
                using var speechBuffer = new SpeechChunkBuffer(source, chunk =>
                {
                    produced = chunk;
                    actualPipeline.Enqueue(chunk);
                });
                long anchor = System.Diagnostics.Stopwatch.GetElapsedTime(0).Ticks;
                long ms = anchor / TimeSpan.TicksPerMillisecond;
                speechBuffer.StartRun(anchor, false);
                speechBuffer.Append(Enumerable.Repeat((short)1000, 16000).ToArray());
                speechBuffer.OnSpeech(new SpeechEvent(SpeechEventKind.Started, ms, ms + 500, ms, .9f));
                speechBuffer.OnSpeech(new SpeechEvent(SpeechEventKind.Ended, ms + 1000, ms + 1000, ms, .1f));
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (actualPipeline.Saved == 0 && actualPipeline.Failed == 0)
                    await Task.Delay(10, timeout.Token);
                while (actualPipeline.Processed == 0) await Task.Delay(10, timeout.Token);
                Check(actualPipeline.Saved == 2 && creations == 1, "Actual speech chunk reaches the lazy local provider");
            }
            var rows = speechStore.ReadRecent();
            Check(rows[0].StartUtc == produced!.StartUtc && rows[1].EndUtc == produced.EndUtc
                && rows[1].StartUtc == rows[0].EndUtc && rows[0].EndUtc == produced.StartUtc.AddSeconds(.5),
                "Model offsets map to bounded non-overlapping capture timestamps");
            Check(rows[1].Text == "moves" && rows[0].Text == "Example window", "Overlapping word appears exactly once");
            Check(rows.All(r => r.Language == "hi" && r.Model == "MSpider3/whisper-hindi2hinglish-swift-ct2"
                && r.Confidence == .87 && r.CaptureSessionId == produced.CaptureSessionId),
                "Routed language, model, confidence and capture session survive JSON reload");
            var jsonFiles = Directory.GetFiles(Path.Combine(directory, "speech"));
            Check(jsonFiles.Length == 2 && jsonFiles.All(p => Path.GetExtension(p) == ".json"
                && File.ReadAllText(p).Contains("\"ExpiresUtc\"")), "Only timestamped JSON with expiry is present");
            clock.Now = rows[1].ExpiresUtc;
            var restarted = new LocalTranscriptStore(Path.Combine(directory, "speech"), clock);
            Check(restarted.PurgeExpired() == 2 && restarted.ReadRecent().Count == 0
                && Directory.GetFiles(Path.Combine(directory, "speech")).Length == 0, "Startup purge deletes files expired while Hearly was closed");
            Check(provider.Disposed, "Worker-owned local provider is disposed on shutdown");
            Check(produced is not null && produced.Pcm.All(b => b == 0), "Actual speech chunk cleared after provider consumption");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
