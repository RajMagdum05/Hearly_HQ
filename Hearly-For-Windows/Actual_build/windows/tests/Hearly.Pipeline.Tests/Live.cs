using System.Diagnostics;
using System.IO;
using Hearly.Audio;
using Hearly.Listen;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

/// <summary>Plays audio from a separate, differently named process so the real detector sees an eligible app.</summary>
internal static class Probe
{
    // args: <deviceId|default> <leadToneSeconds> <gapSeconds> <label=path>...
    internal static async Task<int> PlayAsync(string[] a)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = a[0] == "default" ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : enumerator.GetDevice(a[0]);
        double lead = double.Parse(a[1]), gap = double.Parse(a[2]);
        int rate = device.AudioClient.MixFormat.SampleRate;
        using var output = new WasapiOut(device, AudioClientShareMode.Shared, false, 100);
        var parts = new List<ISampleProvider>();
        ISampleProvider Silence(double s) => new OffsetSampleProvider(new SilenceProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, 2)).ToSampleProvider()) { Take = TimeSpan.FromSeconds(s) };
        if (lead > 0)
        {   // quiet tone so the app is detected as "playing" before speech starts
            var tone = new SignalGenerator(rate, 2) { Gain = 0.05, Frequency = 330, Type = SignalGeneratorType.Sin }.Take(TimeSpan.FromSeconds(lead));
            parts.Add(tone);
        }
        foreach (var item in a.Skip(3))
        {
            var path = item[(item.IndexOf('=') + 1)..];
            var reader = new AudioFileReader(path);
            ISampleProvider s = reader.ToSampleProvider();
            if (s.WaveFormat.Channels == 1) s = new MonoToStereoSampleProvider(s);
            if (s.WaveFormat.SampleRate != rate) s = new WdlResamplingSampleProvider(s, rate);
            parts.Add(s);
            if (gap > 0) parts.Add(Silence(gap));
        }
        var chain = new ConcatenatingSampleProvider(parts);
        output.Init(chain.ToWaveProvider());
        output.Play();
        while (output.PlaybackState == PlaybackState.Playing) await Task.Delay(100);
        await Task.Delay(500);
        return 0;
    }

    internal static Process Start(string deviceId, double lead, double gap, IEnumerable<string> labeledFiles)
    {
        var self = Environment.ProcessPath!;
        var copy = Path.Combine(Path.GetDirectoryName(self)!, $"PlaybackProbe-{Guid.NewGuid():N}.exe");
        File.Copy(self, copy);
        var info = new ProcessStartInfo(copy) { UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("--probe"); info.ArgumentList.Add(deviceId);
        info.ArgumentList.Add(lead.ToString(System.Globalization.CultureInfo.InvariantCulture));
        info.ArgumentList.Add(gap.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var f in labeledFiles) info.ArgumentList.Add(f);
        return Process.Start(info)!;
    }

    internal static void Cleanup()
    {
        foreach (var f in Directory.GetFiles(AppContext.BaseDirectory, "PlaybackProbe-*.exe"))
            try { File.Delete(f); } catch { }
    }
}

internal static class Endpoints
{
    internal static int List()
    {
        using var e = new MMDeviceEnumerator();
        string defId = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID;
        foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            Console.WriteLine($"{(d.ID == defId ? "DEFAULT " : "        ")}{d.FriendlyName} | volume {d.AudioEndpointVolume.MasterVolumeLevelScalar:P0} muted={d.AudioEndpointVolume.Mute} | mix {d.AudioClient.MixFormat.SampleRate} Hz x{d.AudioClient.MixFormat.Channels}\n         id={d.ID}");
        }
        return 0;
    }

    private static (float Volume, bool Mute) Endpoint(string id, float? volume, bool? mute)
    {   // Short-lived NAudio enumerator: it must not coexist with Hearly's own COM enumerator in Scan().
        using var e = new MMDeviceEnumerator();
        using var d = e.GetDevice(id);
        var v = d.AudioEndpointVolume;
        var old = (v.MasterVolumeLevelScalar, v.Mute);
        if (volume.HasValue) v.MasterVolumeLevelScalar = volume.Value;
        if (mute.HasValue) v.Mute = mute.Value;
        return old;
    }

    /// <summary>Plays tone + speech from a probe process on each endpoint at normal volume, zero volume and muted;
    /// the production detector and capture must still receive the speech.</summary>
    internal static async Task<int> CaptureMatrix(string wav)
    {
        var devices = new List<(string Id, string Name)>();
        using (var e = new MMDeviceEnumerator())
            foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) devices.Add((d.ID, d.FriendlyName));
        bool allPass = true;
        foreach (var (id, name) in devices)
        {
            foreach (var state in new[] { "normal volume", "volume 0%", "muted" })
            {
                var (oldVol, oldMute) = Endpoint(id, null, null);
                try
                {
                    if (state == "volume 0%") Endpoint(id, 0f, false);
                    else if (state == "muted") Endpoint(id, Math.Max(oldVol, 0.2f), true);
                    else Endpoint(id, oldVol < 0.05f ? 0.2f : oldVol, false);
                    var r = await RunOne(id, wav);
                    Console.WriteLine($"[{name} | {state}] detected in {r.DetectSeconds:F2}s as '{r.Label}'; captured {r.Seconds:F1}s, peak {r.Peak}; VAD chunks {r.Chunks} ({r.ChunkSeconds:F1}s speech, RMS {r.Rms:F0}); first chunk starts {r.FirstChunkOffset:F1}s after playback start");
                    bool pass = r.Chunks > 0 && r.Peak > 100;
                    Console.WriteLine(pass ? "   PASS" : "   FAIL"); allPass &= pass;
                }
                finally { Endpoint(id, oldVol, oldMute); }
            }
        }
        Probe.Cleanup();
        Console.WriteLine($"Volume/mute restored. Matrix {(allPass ? "PASS" : "FAIL")}");
        return allPass ? 0 : 1;
    }

    private sealed record Result(double DetectSeconds, string Label, double Seconds, int Peak, int Chunks, double ChunkSeconds, double Rms, double FirstChunkOffset);

    private static async Task<Result> RunOne(string deviceId, string wav)
    {
        var clock = Stopwatch.StartNew();
        var playStart = DateTimeOffset.UtcNow;
        using var probe = Probe.Start(deviceId, 3, 0, ["x=" + wav]);
        AudioSessionDiscovery.DetectedSource? found = null;
        while (found is null && clock.Elapsed < TimeSpan.FromSeconds(15))
        {
            found = AudioSessionDiscovery.Scan().FirstOrDefault(s => s.Source.ProcessId == probe.Id && s.HasSignal);
            if (found is null) await Task.Delay(250);
        }
        if (found is null) return new(-1, "(not detected)", 0, 0, 0, 0, 0, 0);
        double detect = clock.Elapsed.TotalSeconds;
        int chunks = 0, peak = 0; double chunkSec = 0, sumSq = 0, n = 0, first = -1;
        var monitor = new SessionAudioMonitor(found.Source, detectSpeech: true, onChunk: c =>
        {
            Interlocked.Increment(ref chunks);
            chunkSec += (c.EndUtc - c.StartUtc).TotalSeconds;
            if (first < 0) first = (c.StartUtc - playStart).TotalSeconds;
            for (int i = 0; i + 1 < c.Pcm.Length; i += 2) { short s = BitConverter.ToInt16(c.Pcm, i); sumSq += (double)s * s; n++; }
            c.Dispose();
        });
        try
        {
            while (!probe.HasExited && !monitor.Completion.IsCompleted) { peak = Math.Max(peak, monitor.ReadSnapshot().Peak); await Task.Delay(100); }
            if (!monitor.Completion.IsCompleted) await Task.Delay(2500); // VAD end padding
        }
        finally { try { await monitor.StopAsync(); } catch (InvalidOperationException) { /* the probe app exited: expected */ } }
        var snap = monitor.ReadSnapshot();
        return new(detect, found.Source.Label, snap.CapturedSeconds, peak, chunks, chunkSec, n == 0 ? 0 : Math.Sqrt(sumSq / n), first);
    }
}
