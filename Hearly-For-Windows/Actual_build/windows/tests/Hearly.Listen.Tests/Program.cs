using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Hearly.Listen;
using Hearly.Listen.Vad;

if (args is ["--discover"])
{
    foreach (var source in AudioSessionDiscovery.Scan(Console.WriteLine))
        Console.WriteLine($"{source.Source.Label}: active; {(source.HasSignal ? "signal" : "no measurable sound")}");
    return;
}

if (args is ["--watch"])
{
    Console.WriteLine("Watching playback sessions every 250 ms. Press Ctrl+C to stop.");
    Console.WriteLine("Only process identity and signal levels are displayed.");
    using var stop = new CancellationTokenSource();
    ConsoleCancelEventHandler cancel = (_, e) =>
    {
        e.Cancel = true;
        stop.Cancel();
    };
    Console.CancelKeyPress += cancel;
    try
    {
        string? previous = null;
        while (!stop.IsCancellationRequested)
        {
            var sources = AudioSessionDiscovery.Scan();
            var status = sources.Count == 0
                ? "No active playback sessions."
                : string.Join(" | ", sources.Select(s =>
                    $"{s.Source.Label} (PID {s.Source.ProcessId}): {(s.HasSignal ? "sound" : "silent")}"));
            if (status != previous)
            {
                Console.WriteLine($"{DateTimeOffset.Now:HH:mm:ss.fff}  {status}");
                previous = status;
            }
            await Task.Delay(250, stop.Token);
        }
    }
    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    finally { Console.CancelKeyPress -= cancel; }
    return;
}
if (args is ["--tone-target"])
{
    await Task.Delay(1000);
    if (!Tone.Play(4)) throw new InvalidOperationException("Test tone playback failed.");
    await Task.Delay(3000);
    return;
}
if (args is ["--discover-native"])
{
    // The production detector deliberately excludes Hearly processes. Launch
    // the test apphost under a distinct name to exercise a real eligible source.
    var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing test apphost.");
    var probe = Path.Combine(Path.GetDirectoryName(executable)!,
        $"PlaybackProbe-{Guid.NewGuid():N}.exe");
    File.Copy(executable, probe);
    try
    {
        using var tone = Process.Start(new ProcessStartInfo(probe, "--tone-target")
        { UseShellExecute = false, CreateNoWindow = true }) ?? throw new InvalidOperationException("No test process");
        try
        {
            var deadline = Stopwatch.StartNew();
            bool heard = false, becameQuiet = false;
            while (!tone.HasExited && deadline.Elapsed < TimeSpan.FromSeconds(12))
            {
                var detected = AudioSessionDiscovery.Scan()
                    .FirstOrDefault(source => source.Source.ProcessId == tone.Id);
                if (detected?.HasSignal == true && !heard)
                {
                    heard = true;
                    Console.WriteLine($"Detected {detected.Source.Label}: peak={detected.Peak:F4}");
                }
                if (heard && detected?.HasSignal != true && deadline.Elapsed >= TimeSpan.FromSeconds(5))
                    becameQuiet = true;
                await Task.Delay(250);
            }
            Verify(heard, "Independent playback process detected with a real audio signal");
            Verify(becameQuiet, "Playback source stops reporting sound after tone ends");
            Verify(tone.HasExited && tone.ExitCode == 0, "Playback probe exited cleanly");
        }
        finally
        {
            if (!tone.HasExited) { tone.Kill(); await tone.WaitForExitAsync(); }
        }
    }
    finally { File.Delete(probe); }
    return;
}

if (args is ["--silent-target"])
{
    await Task.Delay(TimeSpan.FromSeconds(15));
    return;
}

void Verify(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException($"FAIL: {label}");
    Console.WriteLine($"PASS: {label}");
}

void ExpectInvalid(Action test, string label)
{
    try { test(); }
    catch (ArgumentOutOfRangeException) { Verify(true, label); return; }
    throw new InvalidOperationException($"FAIL: {label}");
}

static async Task<(long Frames, int Peak, int Discontinuities)> Measure(int pid, int seconds,
    CancellationToken token = default)
{
    long frames = 0;
    int peak = 0, discontinuities = 0;
    await ProcessLoopbackCapture.CaptureAsync(pid, TimeSpan.FromSeconds(seconds), (pcm, gap, _) =>
    {
        frames += pcm.Length / ProcessLoopbackCapture.FrameBytes;
        if (gap) discontinuities++;
        for (int i = 0; i < pcm.Length; i += 2)
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(pcm[i..])));
    }, token);
    return (frames, peak, discontinuities);
}

if (args is ["--pid", var id, var length] && int.TryParse(id, out var pid) &&
    int.TryParse(length, out var seconds))
{
    var result = await Measure(pid, seconds);
    Console.WriteLine($"Selected PID {pid}: {result.Frames} frames, peak={result.Peak}, gaps={result.Discontinuities}. No audio saved.");
    return;
}

ExpectInvalid(() => ProcessLoopbackCapture.CaptureAsync(0, TimeSpan.FromSeconds(1), (_, _, _) => { }), "Invalid PID rejected");
var silentSource = new AudioSessionDiscovery.DetectedSource(new AudioSource(1, DateTime.UtcNow, "silent"), false, 0);
var loudSource = new AudioSessionDiscovery.DetectedSource(new AudioSource(2, DateTime.UtcNow, "playing"), true, .5f);
Verify(AudioSessionDiscovery.UniqueSource([silentSource]) == silentSource, "Active silent source remains detectable");
Verify(AudioSessionDiscovery.UniqueSource([silentSource, loudSource]) is null, "Multiple sources require user choice");
Verify(AudioSessionDiscovery.UniqueSource([]) is null, "No source is not selected");
PlaybackSourceSelectionChecks.Run(Verify);
PlaybackPcmNormalizationChecks.Run(Verify);
SpeechChunkBufferChecks.Run(Verify);
ExpectInvalid(() => ProcessLoopbackCapture.CaptureAsync(Environment.ProcessId, TimeSpan.Zero, (_, _, _) => { }), "Zero duration rejected");
ExpectInvalid(() => ProcessLoopbackCapture.CaptureAsync(Environment.ProcessId, TimeSpan.FromSeconds(61), (_, _, _) => { }), "Probe duration capped");
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
try
{
    await Measure(Environment.ProcessId, 1, cancelled.Token);
    throw new InvalidOperationException("FAIL: cancelled capture started");
}
catch (OperationCanceledException) { Verify(true, "Pre-cancelled capture does not start"); }

if (args is ["--normalize-native"])
{
    using var self = Process.GetCurrentProcess();
    var source = AudioSource.FromProcess(self);
    long samples = 0, packets = 0, expectedStart = 0;
    int peak = 0, gaps = 0;
    bool continuous = true;
    var monitor = new SessionAudioMonitor(source, onNormalizedPcm: (pcm, gap, start) =>
    {
        if (gap) gaps++;
        if (packets > 0 && !gap && start != expectedStart) continuous = false;
        if (start <= 0) continuous = false;
        expectedStart = start + pcm.Length * TimeSpan.TicksPerSecond / PlaybackPcmNormalizer.SampleRate;
        foreach (short sample in pcm) peak = Math.Max(peak, Math.Abs((int)sample));
        samples += pcm.Length;
        packets++;
    });
    try
    {
        var deadline = Stopwatch.StartNew();
        while (!monitor.ReadSnapshot().Started && deadline.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (monitor.Completion.IsCompleted) await monitor.Completion;
            await Task.Delay(50);
        }
        Verify(monitor.ReadSnapshot().Started, "Live normalized stream opens");
        Verify(await Task.Run(() => Tone.Play(2)), "Two-second test tone played");
        await Task.Delay(300);
    }
    finally { await monitor.StopAsync(); }

    var raw = monitor.ReadSnapshot();
    Console.WriteLine($"Raw frames={raw.Frames}; normalized samples={samples}; packets={packets}; peak={peak}; gaps={gaps}");
    Verify(samples >= 16000 && peak >= 100, "Live normalized PCM contains real selected-process sound");
    var expectedSamples = raw.Frames * PlaybackPcmNormalizer.SampleRate / ProcessLoopbackCapture.SampleRate;
    Verify(Math.Abs(expectedSamples - samples) <= gaps + 1, "Live sample count follows the exact rate ratio");
    Verify(continuous, "Live normalized timestamps are sample-continuous between gaps");
    return;
}

if (args is ["--speech-native", var speechFile, var musicFile])
{
    async Task<(List<SpeechEvent> Events, SpeechActivitySnapshot Snapshot)> RunPlayback(
        string path, bool stopDuringSpeech = false)
    {
        byte[] wave = File.ReadAllBytes(path);
        var events = new List<SpeechEvent>();
        var chunks = new List<PlaybackChunk>();
        var speechStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var self = Process.GetCurrentProcess();
        var monitor = new SessionAudioMonitor(AudioSource.FromProcess(self), onChunk: chunks.Add,
            detectSpeech: true, onSpeech: speech =>
        {
            events.Add(speech);
            if (speech.Kind == SpeechEventKind.Started) speechStarted.TrySetResult();
        });
        Task<bool>? playing = null;
        try
        {
            var timeout = Stopwatch.StartNew();
            while ((!monitor.ReadSnapshot().Started || monitor.ReadSpeechSnapshot() is not { Ready: true })
                   && timeout.Elapsed < TimeSpan.FromSeconds(10))
            {
                if (monitor.Completion.IsCompleted) await monitor.Completion;
                await Task.Delay(25);
            }
            Verify(monitor.ReadSnapshot().Started && monitor.ReadSpeechSnapshot() is { Ready: true },
                "Native capture and CPU speech detector are ready");
            playing = Task.Run(() => Tone.PlayWave(wave));
            if (stopDuringSpeech)
                await speechStarted.Task.WaitAsync(TimeSpan.FromSeconds(15));
            else
            {
                Verify(await playing, "Fixture played through Windows audio");
                await Task.Delay(800);
            }
        }
        finally
        {
            try { await monitor.StopAsync(); }
            finally
            {
                if (playing is not null) await playing;
                Array.Clear(wave);
            }
        }
        var snapshot = monitor.ReadSpeechSnapshot()!.Value;
        Verify(!snapshot.Ready && !snapshot.InSpeech, "Stopping capture closes the detector");
        Console.WriteLine($"{Path.GetFileName(path)}: {snapshot.StartedSpans} starts, {snapshot.CompletedSpans} ends, {snapshot.DroppedPackets} dropped packets");
        try
        {
            Verify(snapshot.ProducedChunks == chunks.Count && chunks.Count == snapshot.CompletedSpans,
                "Each completed speech span produces exactly one PCM chunk");
            Verify(chunks.All(chunk => chunk.Source.ProcessId == self.Id && chunk.CaptureSessionId != Guid.Empty &&
                chunk.Pcm.Length > 0 && chunk.Pcm.Length <= 30 * 16000 * 2 &&
                chunk.Pcm.Length / 2L * TimeSpan.TicksPerSecond / 16000 == chunk.EndQpcTicks - chunk.StartQpcTicks &&
                chunk.EndUtc > chunk.StartUtc), "Chunks carry exact sample lengths, UTC times, session and source");
            Verify(chunks.Zip(chunks.Skip(1), (a, b) => a.EndQpcTicks <= b.StartQpcTicks).All(x => x),
                "Live speech chunks do not overlap");
            foreach (var chunk in chunks)
                Console.WriteLine($"  {chunk.StartUtc:HH:mm:ss.fff}–{chunk.EndUtc:HH:mm:ss.fff} UTC | {chunk.Pcm.Length} bytes | interrupted={chunk.Interrupted}");
            if (stopDuringSpeech) Verify(chunks.Any(chunk => chunk.Interrupted), "Final PCM chunk is marked interrupted on pause");
            if (chunks.Count > 0)
                Verify(chunks.SelectMany(c => c.Pcm).Any(b => b != 0), "Speech chunks contain captured audio samples");
        }
        finally { foreach (var chunk in chunks) chunk.Dispose(); }
        Verify(chunks.All(chunk => chunk.Pcm.All(b => b == 0)), "All test speech PCM was cleared after inspection");
        return (events, snapshot);
    }

    var speechResult = await RunPlayback(speechFile);
    Verify(speechResult.Events.Any(e => e.Kind == SpeechEventKind.Started) &&
        speechResult.Events.Any(e => e.Kind == SpeechEventKind.Ongoing) &&
        speechResult.Events.Any(e => e.Kind == SpeechEventKind.Ended),
        "Real speech passes through WASAPI, normalization, queue and VAD");
    Verify(speechResult.Snapshot.StartedSpans == speechResult.Snapshot.CompletedSpans &&
        speechResult.Snapshot.DroppedPackets == 0, "Speech spans close and the queue keeps up");
    Verify(speechResult.Events.All(e => e.TsMs > 0 && e.DetectedAtTsMs >= e.TsMs),
        "Speech events use capture-clock timestamps");
    var musicResult = await RunPlayback(musicFile);
    Verify(musicResult.Snapshot.StartedSpans == 0 && musicResult.Snapshot.DroppedPackets == 0,
        "Instrumental music does not produce speech spans in the live capture path");
    var interrupted = await RunPlayback(speechFile, stopDuringSpeech: true);
    Verify(interrupted.Events.Any(e => e.Kind == SpeechEventKind.Ended && e.Interrupted),
        "Pausing capture during actual speech flushes an interrupted span");
    return;
}

if (args is not ["--native"]) return;
Console.WriteLine("Native test: capturing only this test process. Playing a quiet synthetic tone, no microphone or disk recording.");
using (var stop = new CancellationTokenSource())
{
    var firstPacket = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var running = ProcessLoopbackCapture.CaptureAsync(Environment.ProcessId, TimeSpan.FromSeconds(15),
        (_, _, _) => firstPacket.TrySetResult(), stop.Token);
    try
    {
        await firstPacket.Task.WaitAsync(TimeSpan.FromSeconds(10));
        stop.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(3));
        throw new InvalidOperationException("FAIL: active capture did not cancel");
    }
    catch (OperationCanceledException) when (stop.IsCancellationRequested)
    {
        Verify(true, "Active capture stops on cancellation");
    }
    finally
    {
        stop.Cancel();
        try { await running; } catch (OperationCanceledException) { }
    }
}
using (var self = Process.GetCurrentProcess())
{
    var source = AudioSource.FromProcess(self);
    var stale = new SessionAudioMonitor(source with { StartedUtc = source.StartedUtc.AddSeconds(-1) });
    try
    {
        await stale.Completion;
        throw new InvalidOperationException("FAIL: stale process identity accepted");
    }
    catch (InvalidOperationException e) when (e.Message.Contains("restarted"))
    {
        Verify(true, "Stale source identity rejected");
    }
    finally { try { await stale.StopAsync(); } catch (InvalidOperationException) { } }

    for (int pass = 0; pass < 2; pass++)
    {
        var monitor = new SessionAudioMonitor(source);
        try
        {
            var deadline = Stopwatch.StartNew();
            while (!monitor.ReadSnapshot().Started && deadline.Elapsed < TimeSpan.FromSeconds(10))
            {
                if (monitor.Completion.IsCompleted) await monitor.Completion;
                await Task.Delay(50);
            }
            Verify(monitor.ReadSnapshot().Started, pass == 0 ? "Session worker starts" : "Session worker resumes using same identity");
            Verify(await Task.Run(() => Tone.Play()), "Session tone playback accepted");
            await Task.Delay(300);
            Verify(monitor.ReadSnapshot().Frames > 0, "Session worker receives PCM");
        }
        finally
        {
            await monitor.StopAsync();
            await monitor.StopAsync();
            Verify(monitor.Completion.IsCompleted, "Session worker stops and releases stream; repeated stop is safe");
        }
    }
}
var measure = Measure(Environment.ProcessId, 4);
await Task.Delay(1200);
var playback = Task.Run(() => Tone.Play());
var native = await measure;
Verify(await playback, "Synthetic playback accepted");
Console.WriteLine($"Frames={native.Frames}, peak={native.Peak}, gaps={native.Discontinuities}");
Verify(native.Frames > 0 && native.Peak >= 100, "Selected-process audio received above the silence floor");
using var silent = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--silent-target")
{
    UseShellExecute = false, CreateNoWindow = true
}) ?? throw new InvalidOperationException("Failed to start silent test process");
try
{
    var isolation = Measure(silent.Id, 4);
    await Task.Delay(1200);
    Verify(await Task.Run(() => Tone.Play()), "Second synthetic playback accepted");
    var isolated = await isolation;
    Console.WriteLine($"Other process frames={isolated.Frames}, peak={isolated.Peak}");
    Verify(isolated.Frames > 0 && isolated.Peak <= 4, "Unrelated audio excluded (near-silence, allowing PCM conversion noise)");
}
finally { if (!silent.HasExited) silent.Kill(); }

static class Tone
{
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(byte[] wave, IntPtr module, uint flags);

    internal static bool PlayWave(byte[] wave) => PlaySound(wave, IntPtr.Zero, 0x4 | 0x2);

    internal static bool Play(int seconds = 1)
    {
        int count = 44100 * seconds;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8); writer.Write(36 + count * 2); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1);
        writer.Write(count); writer.Write(count * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(count * 2);
        for (int i = 0; i < count; i++)
            writer.Write((short)(Math.Sin(2 * Math.PI * 523.25 * i / count) * 1000));
        return PlaySound(stream.ToArray(), IntPtr.Zero, 0x4 | 0x2); // memory, synchronous, no default sound
    }
}



