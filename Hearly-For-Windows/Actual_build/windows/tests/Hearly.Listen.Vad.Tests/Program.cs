using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Hearly.Listen.Vad;
using NAudio.Wave;

// Hearly.Listen.Vad.Tests: repeatable harness for the Silero VAD component. All audio is local.
//   dotnet run -c Release -- --checks                       behaviour checks (exit code 1 on failure)
//   dotnet run -c Release -- --eval [--out results.md]      accuracy + latency + CPU/RAM on fixtures/manifest.json
//   dotnet run -c Release -- --sweep                        threshold / hangover sweep
//   dotnet run -c Release -- --probs in.wav out.csv         per-window probabilities (parity check vs python)
//   dotnet run -c Release -- --media file.mp4 [minutes]     unlabeled real recording: speech ratio, spans, CPU
var fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
if (!Directory.Exists(fixtures)) fixtures = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../fixtures"));

if (args.Contains("--checks")) return Checks.Run(fixtures);
if (args.Contains("--eval")) { Eval.Run(fixtures, args, sweep: false); return 0; }
if (args.Contains("--sweep")) { Eval.Run(fixtures, args, sweep: true); return 0; }
if (args.Length == 3 && args[0] == "--probs") { Eval.Probs(args[1], args[2]); return 0; }
if (args.Length >= 2 && args[0] == "--media") { Eval.Media(args[1], args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 10); return 0; }
if (args.Length == 3 && args[0] == "--convert")
{
    using var rd = new MediaFoundationReader(args[1]);
    using var rs = new MediaFoundationResampler(rd, new WaveFormat(16000, 16, 1)) { ResamplerQuality = 60 };
    WaveFileWriter.CreateWaveFile(args[2], rs);
    return 0;
}
Console.WriteLine("Use --checks, --eval, --sweep, --probs or --media.");
return 2;

static class Wav
{
    public static short[] Read16kMono(string path)
    {
        using var r = new WaveFileReader(path);
        if (r.WaveFormat.SampleRate != 16000 || r.WaveFormat.Channels != 1 || r.WaveFormat.BitsPerSample != 16)
            throw new InvalidDataException($"{path}: need 16 kHz mono PCM16");
        var bytes = new byte[r.Length]; int n = 0, k;
        while (n < bytes.Length && (k = r.Read(bytes, n, bytes.Length - n)) > 0) n += k;
        var s = new short[n / 2]; Buffer.BlockCopy(bytes, 0, s, 0, n / 2 * 2); return s;
    }
}

sealed record Case(string File, string Category, string Language, int DurationMs, int[][] SpeechLabelsMs, string Note);

static class Eval
{
    public static List<Case> Manifest(string dir) =>
        JsonSerializer.Deserialize<List<Case>>(File.ReadAllText(Path.Combine(dir, "manifest.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    public sealed record Run1(List<SpeechEvent> Events, double ProcessMs, double[] PushMs, long Windows);

    public static Run1 Process(short[] pcm, SpeechDetectorOptions o, SileroVadModel model, int chunk = 512, long t0 = 0)
    {
        var ev = new List<SpeechEvent>();
        using var d = new SpeechDetector(o, model);
        d.SpeechChanged += ev.Add;
        var times = new List<double>(pcm.Length / chunk + 1);
        var sw = new Stopwatch(); var total = Stopwatch.StartNew();
        for (int i = 0; i < pcm.Length; i += chunk)
        {
            int n = Math.Min(chunk, pcm.Length - i);
            sw.Restart();
            d.Push(pcm.AsSpan(i, n), t0 + i * 1000L / 16000);
            sw.Stop(); times.Add(sw.Elapsed.TotalMilliseconds);
        }
        d.Flush();
        return new Run1(ev, total.Elapsed.TotalMilliseconds, times.ToArray(), d.WindowsProcessed);
    }

    public static List<(long s, long e)> Spans(List<SpeechEvent> ev) =>
        ev.Where(e => e.Kind == SpeechEventKind.Ended).Select(e => (e.SpanStartTs, e.TsMs)).ToList();

    static List<(long s, long e)> MergeLabels(int[][] l, int joinMs)
    {
        var r = new List<(long, long)>();
        foreach (var x in l.OrderBy(x => x[0]))
            if (r.Count > 0 && x[0] - r[^1].Item2 < joinMs) r[^1] = (r[^1].Item1, Math.Max(r[^1].Item2, x[1]));
            else r.Add((x[0], x[1]));
        return r;
    }

    public sealed record Score(double SpeechSec, double Recall, double FalseAlarmSec, double Precision, int LabelSegs, int Detected, int Missed, int FalseSpans,
        double OnsetLatMeanMs, double OnsetLatMaxMs, double EndLatMeanMs, int Detections);

    // Frame-level scoring on 10 ms frames. Boundaries get a tolerance band that is excluded from scoring.
    public static Score Evaluate(Case c, List<SpeechEvent> ev, int joinMs, int tolMs = 200)
    {
        int frames = c.DurationMs / 10 + 1;
        var lab = MergeLabels(c.SpeechLabelsMs, joinMs);
        var gt = new bool[frames]; var band = new bool[frames];
        foreach (var (s, e) in lab)
        {
            for (long t = s; t < e; t += 10) gt[Math.Min(frames - 1, t / 10)] = true;
            for (long t = s - tolMs; t < s + tolMs; t += 10) if (t >= 0) band[Math.Min(frames - 1, t / 10)] = true;
            for (long t = e - tolMs; t < e + tolMs; t += 10) if (t >= 0) band[Math.Min(frames - 1, t / 10)] = true;
        }
        var spans = Spans(ev);
        var pr = new bool[frames];
        foreach (var (s, e) in spans) for (long t = Math.Max(0, s); t < e; t += 10) pr[Math.Min(frames - 1, t / 10)] = true;
        int tp = 0, fn = 0, fp = 0, tn = 0;
        for (int i = 0; i < frames; i++)
        {
            if (band[i]) continue;
            if (gt[i] && pr[i]) tp++; else if (gt[i]) fn++; else if (pr[i]) fp++; else tn++;
        }
        int detected = 0; var onset = new List<double>(); var endl = new List<double>();
        foreach (var (s, e) in lab)
        {
            var hit = ev.FirstOrDefault(x => x.Kind == SpeechEventKind.Started && x.SpanStartTs >= s - 400 && x.SpanStartTs <= s + 1500);
            if (hit.Kind == SpeechEventKind.Started) { detected++; onset.Add(Math.Max(0, hit.DetectedAtTsMs - s)); }
            var endEv = ev.FirstOrDefault(x => x.Kind == SpeechEventKind.Ended && x.SpanStartTs <= e && x.TsMs >= e - 400 && x.DetectedAtTsMs >= e);
            if (endEv.Kind == SpeechEventKind.Ended) endl.Add(endEv.DetectedAtTsMs - e);
        }
        int falseSpans = spans.Count(sp => !lab.Any(l => sp.s < l.e + tolMs && sp.e > l.s - tolMs));
        return new Score(gt.Count(x => x) * .01, tp + fn == 0 ? double.NaN : tp / (double)(tp + fn), fp * .01,
            tp + fp == 0 ? double.NaN : tp / (double)(tp + fp), lab.Count, detected, lab.Count - detected, falseSpans,
            onset.Count == 0 ? double.NaN : onset.Average(), onset.Count == 0 ? double.NaN : onset.Max(),
            endl.Count == 0 ? double.NaN : endl.Average(), spans.Count);
    }

    public static void Run(string dir, string[] args, bool sweep)
    {
        var cases = Manifest(dir);
        var sb = new StringBuilder();
        void P(string s = "") { Console.WriteLine(s); sb.AppendLine(s); }
        var proc = Process_.Current;
        P($"# Silero VAD results ({DateTime.Now:yyyy-MM-dd HH:mm})");
        P($"CPU: {Environment.ProcessorCount} logical cores; ONNX Runtime CPU, 1 intra-op thread; model {new FileInfo(SileroVadModel.DefaultModelPath).Length / 1024} KB");
        P();
        var configs = sweep
            ? (from th in new[] { .3f, .4f, .5f, .6f, .7f } from ms in new[] { 300, 500 } select (th, ms))
            : [(0.5f, 400)];
        using var model = new SileroVadModel();
        foreach (var (th, minSil) in configs)
        {
            var o = new SpeechDetectorOptions { Threshold = th, MinSilenceMs = minSil, PreRollMs = 0, PostPadMs = 0, MinSpeechMs = 200 };
            P($"## threshold {th:0.00}, neg {o.NegativeOrDefault:0.00}, minSilence {minSil} ms, minSpeech {o.MinSpeechMs} ms, pads 0");
            P("| file | category | lang | speech s | recall | prec | FA s | segs det/miss | false spans | onset lat ms (mean/max) | end lat ms | spans |");
            P("|---|---|---|---|---|---|---|---|---|---|---|---|");
            double totSpeech = 0, tpAll = 0, fpAll = 0, silSec = 0, silFa = 0; var allPush = new List<double>(); double cpuMs = 0, audioMs = 0;
            foreach (var c in cases)
            {
                var pcm = Wav.Read16kMono(Path.Combine(dir, c.File));
                var cpu0 = proc.CpuMs();
                var r = Process(pcm, o, model);
                cpuMs += proc.CpuMs() - cpu0; audioMs += pcm.Length / 16.0;
                allPush.AddRange(r.PushMs.Where((_, i) => true));
                var s = Evaluate(c, r.Events, minSil);
                if (c.SpeechLabelsMs.Length == 0) { silSec += c.DurationMs / 1000.0; silFa += s.FalseAlarmSec; }
                else { totSpeech += s.SpeechSec; tpAll += s.Recall * s.SpeechSec; fpAll += s.FalseAlarmSec; }
                P($"| {c.File} | {c.Category} | {c.Language} | {s.SpeechSec:0.0} | {F(s.Recall)} | {F(s.Precision)} | {s.FalseAlarmSec:0.00} | {s.Detected}/{s.Missed} | {s.FalseSpans} | {s.OnsetLatMeanMs:0}/{s.OnsetLatMaxMs:0} | {s.EndLatMeanMs:0} | {s.Detections} |");
            }
            P();
            P($"Overall recall {tpAll / totSpeech:P1}; false-alarm {fpAll:0.0} s in speech files; non-speech false alarm {silFa:0.00} s of {silSec:0} s ({silFa / silSec:P2}).");
            allPush.Sort();
            P($"Per-32ms-window cost: p50 {allPush[allPush.Count / 2]:0.000} ms, p95 {allPush[(int)(allPush.Count * .95)]:0.000} ms, max {allPush[^1]:0.00} ms. CPU time {cpuMs / 1000:0.0} s for {audioMs / 1000:0} s audio = RTF {cpuMs / audioMs:0.0000} (~{cpuMs / audioMs * 100:0.00}% of one core at real time).");
            P();
        }
        P($"Peak working set {proc.PeakWorkingSetMb():0} MB, managed heap {GC.GetTotalMemory(false) / 1048576.0:0.0} MB (whole harness incl. fixtures).");
        var outIdx = Array.IndexOf(args, "--out");
        if (outIdx >= 0) File.WriteAllText(args[outIdx + 1], sb.ToString());
    }

    static string F(double v) => double.IsNaN(v) ? "n/a" : v.ToString("P1");

    public static void Probs(string wav, string csv)
    {
        var pcm = Wav.Read16kMono(wav);
        using var m = new SileroVadModel();
        var sb = new StringBuilder(); var w = new float[512];
        for (int i = 0; i + 512 <= pcm.Length; i += 512)
        {
            for (int k = 0; k < 512; k++) w[k] = pcm[i + k] / 32768f;
            sb.AppendLine(m.Predict(w).ToString("R", CultureInfo.InvariantCulture));
        }
        File.WriteAllText(csv, sb.ToString());
    }

    // Decode any media file Windows Media Foundation can read to 16 kHz mono PCM16 (first `minutes`).
    public static void Media(string path, double minutes)
    {
        using var reader = new MediaFoundationReader(path);
        var fmt = new WaveFormat(16000, 16, 1);
        using var res = new MediaFoundationResampler(reader, fmt) { ResamplerQuality = 60 };
        int maxBytes = (int)(minutes * 60 * 16000 * 2);
        var buf = new byte[Math.Min(maxBytes, 16000 * 2 * 3600)]; int n = 0, k;
        while (n < buf.Length && (k = res.Read(buf, n, Math.Min(65536, buf.Length - n))) > 0) n += k;
        var pcm = new short[n / 2]; Buffer.BlockCopy(buf, 0, pcm, 0, n / 2 * 2);
        var proc = Process_.Current; using var model = new SileroVadModel();
        var cpu0 = proc.CpuMs();
        var o = new SpeechDetectorOptions();
        var r = Process(pcm, o, model);
        var cpu = proc.CpuMs() - cpu0;
        var spans = Spans(r.Events);
        double speech = spans.Sum(s => (s.e - s.s) / 1000.0), dur = pcm.Length / 16000.0;
        Console.WriteLine($"{Path.GetFileName(path)}: decoded {dur:0.0} s; {spans.Count} spans; speech {speech:0.0} s ({speech / dur:P1}); " +
            $"longest {spans.Max(s => (s.e - s.s) / 1000.0):0.0} s; median {spans.Select(s => (s.e - s.s) / 1000.0).OrderBy(x => x).ElementAt(spans.Count / 2):0.0} s; " +
            $"CPU {cpu / 1000:0.00} s (RTF {cpu / (dur * 1000):0.0000}); peak WS {proc.PeakWorkingSetMb():0} MB");
        Console.WriteLine("first spans (s): " + string.Join(", ", spans.Take(12).Select(s => $"{s.s / 1000.0:0.0}-{s.e / 1000.0:0.0}")));
    }
}

sealed class Process_
{
    readonly Process _p = Process.GetCurrentProcess();
    public static Process_ Current { get; } = new();
    public double CpuMs() { _p.Refresh(); return _p.TotalProcessorTime.TotalMilliseconds; }
    public double PeakWorkingSetMb() { _p.Refresh(); return _p.PeakWorkingSet64 / 1048576.0; }
}

static class Checks
{
    static int _fail;
    static void Ok(bool cond, string name, string detail = "")
    {
        Console.WriteLine($"{(cond ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : "  (" + detail + ")")}");
        if (!cond) _fail++;
    }

    static short[] Tone(double sec, double hz = 220, double amp = 8000)
    { var s = new short[(int)(sec * 16000)]; for (int i = 0; i < s.Length; i++) s[i] = (short)(amp * Math.Sin(2 * Math.PI * hz * i / 16000)); return s; }

    public static int Run(string dir)
    {
        var o = () => new SpeechDetectorOptions { PreRollMs = 300, PostPadMs = 200 };
        using var model = new SileroVadModel();
        var cases = Eval.Manifest(dir);
        var speech = Wav.Read16kMono(Path.Combine(dir, cases.First(c => c.File == "speech_tts_en_1.wav").File));
        var label = cases.First(c => c.File == "speech_tts_en_1.wav").SpeechLabelsMs;

        // 1. start / ongoing / end all occur, with timestamps near truth.
        var r = Eval.Process(speech, o(), model, t0: 5000);
        var started = r.Events.Where(e => e.Kind == SpeechEventKind.Started).ToList();
        var ended = r.Events.Where(e => e.Kind == SpeechEventKind.Ended).ToList();
        Ok(started.Count == 1 && ended.Count == 1 && r.Events.Any(e => e.Kind == SpeechEventKind.Ongoing), "start, ongoing and end are all reported", $"{started.Count} start, {ended.Count} end");
        long trueStart = 5000 + label[0][0], trueEnd = 5000 + label[^1][1];
        Ok(started.Count > 0 && Math.Abs(started[0].SpanStartTs - (trueStart - 300)) < 350, "span start timestamp within 350 ms of truth minus pre-roll", $"start {started[0].SpanStartTs - 5000} vs label {label[0][0]}");
        Ok(ended.Count > 0 && Math.Abs(ended[0].TsMs - (trueEnd + 200)) < 450, "span end timestamp within 450 ms of truth plus post-pad", $"end {ended[0].TsMs - 5000} vs label {label[^1][1]}");
        Ok(started[0].DetectedAtTsMs >= started[0].SpanStartTs, "Started is detected after the span start (confirmation delay)", $"{started[0].DetectedAtTsMs - started[0].SpanStartTs} ms");

        // 2. chunk-size invariance: 1-sample trickle vs 4096 blocks give identical events.
        var a = Eval.Process(speech, o(), model, chunk: 7).Events; var b = Eval.Process(speech, o(), model, chunk: 4096).Events;
        Ok(a.SequenceEqual(b), "identical events for 7-sample and 4096-sample chunks", $"{a.Count} events");

        // 3. silence and a pure tone produce nothing.
        var sil = new short[16000 * 5];
        Ok(Eval.Process(sil, o(), model).Events.Count == 0, "digital silence produces no events");
        Ok(Eval.Process(Tone(5), o(), model).Events.Count == 0, "pure 220 Hz tone produces no events");

        // 4. a 100 ms click burst is rejected by MinSpeech.
        var click = new short[16000 * 2]; var rnd = new Random(1);
        for (int i = 16000; i < 16000 + 1600; i++) click[i] = (short)rnd.Next(-20000, 20000);
        Ok(Eval.Process(click, o(), model).Events.Count == 0, "100 ms noise burst is not speech");

        // 5. short pause is joined, long pause splits.
        var core = speech[(label[0][0] * 16)..(label[^1][1] * 16)];
        var gapShort = Join(core, new short[(int)(16000 * .25)], core);
        var gapLong = Join(core, new short[(int)(16000 * 1.2)], core);
        Ok(Eval.Process(gapShort, o(), model).Events.Count(e => e.Kind == SpeechEventKind.Ended) == 1, "250 ms pause is joined into one span");
        Ok(Eval.Process(gapLong, o(), model).Events.Count(e => e.Kind == SpeechEventKind.Ended) == 2, "1.2 s pause yields two spans");
        var two = Eval.Spans(Eval.Process(gapLong, o(), model).Events);
        Ok(two.Count == 2 && two[1].s >= two[0].e, "padded spans never overlap", $"{two[0].e} <= {two[1].s}");

        // 6. discontinuity closes the span as Interrupted, and re-anchors.
        var ev = new List<SpeechEvent>();
        using (var d = new SpeechDetector(o(), model))
        {
            d.SpeechChanged += ev.Add;
            d.Push(speech.AsSpan(0, 16000 * 2), 0);
            d.Push(speech.AsSpan(16000 * 2, 8000), 2000 + 5000);   // 5 s timestamp jump
            d.Flush();
        }
        Ok(ev.Any(e => e.Kind == SpeechEventKind.Ended && e.Interrupted), "timestamp gap closes the open span as Interrupted");

        // 7. forced split on very long speech.
        var longSp = Wav.Read16kMono(Path.Combine(dir, "speech_long_continuous.wav"));
        var lo = o(); lo.MaxSpeechMs = 8000; lo.MinSilenceMs = 3000;
        var lr = Eval.Process(longSp, lo, model).Events;
        var forced = lr.Count(e => e.Kind == SpeechEventKind.Ended && e.ForcedSplit);
        Ok(forced >= 1 && Eval.Spans(lr).All(s => s.e - s.s <= 8500), "MaxSpeechMs forces bounded spans", $"{forced} forced splits, longest {Eval.Spans(lr).Max(s => s.e - s.s)} ms");

        // 8. model is not corrupted after Reset (same input, same probabilities).
        var m2 = new float[512]; for (int i = 0; i < 512; i++) m2[i] = speech[8000 + i] / 32768f;
        model.Reset(); var p1 = model.Predict(m2); model.Reset(); var p2 = model.Predict(m2);
        Ok(p1 == p2, "Reset gives reproducible probabilities", $"{p1:0.0000}");

        Console.WriteLine(_fail == 0 ? "ALL CHECKS PASSED" : $"{_fail} CHECK(S) FAILED");
        return _fail == 0 ? 0 : 1;
    }

    static short[] Join(params short[][] parts) => parts.SelectMany(p => p).ToArray();
}
