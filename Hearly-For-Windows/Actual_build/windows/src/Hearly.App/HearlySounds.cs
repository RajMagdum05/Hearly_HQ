using System.IO;
using System.Media;

namespace Hearly.App;

/// <summary>
/// Hearly's interface sounds. Every sound is synthesised here at startup (soft sine "glass" tones with a fast
/// attack and a gentle exponential decay), so there are no audio files and no third-party licences; see
/// SOUNDS-LICENSES.md. Peaks sit at about -24 dBFS so they stay quiet next to other apps. Each sound is
/// rendered once into memory and pre-loaded, so playing it is a single async call with no disk access.
/// </summary>
internal static class HearlySounds
{
    internal enum Cue { Appear, ListenStart, ListenStop, Answer }

    // ---- The pop (RAjj's sound, see SOUNDS-LICENSES.md) ----------------------------------------------------------
    // Open: the capsule appears, or the panel opens on hover. Close: the panel folds back or the capsule hides; it is
    // the same pop two semitones lower and 3 dB quieter, so closing sounds like the open in reverse. Both files are
    // trimmed to start on the pop (200 ms with a soft fade) and stored at -12 / -15 dBFS peak.
    internal enum PopKind { Open, Close }

    /// <summary>The one place to set how loud the pop is, in dB applied to both files: -2 dB, then 10% quieter at
    /// RAjj's request (x0.9, -0.9 dB), puts the open pop at about -14.9 dBFS peak and the close pop at -17.9 dBFS.</summary>
    internal static readonly double PopGainDb = -2.0 + 20 * Math.Log10(0.9);

    /// <summary>A click within this long before a pop wins: the pop is skipped, so a button that also opens or
    /// closes the panel is heard as one click, not click-plus-pop.</summary>
    internal static readonly TimeSpan ClickHidesPop = TimeSpan.FromMilliseconds(150);
    private static long _lastClick = long.MinValue / 2;
    internal static void NoteClick() => _lastClick = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>Never two pops closer together than this (a quick hover in and out, a close that turns around).</summary>
    internal static readonly TimeSpan PopSpacing = TimeSpan.FromMilliseconds(250);

    private static readonly Dictionary<PopKind, SoundPlayer?> Pops = new()
    {
        [PopKind.Open] = LoadResource("Hearly.Sounds.PopOpen.wav"),
        [PopKind.Close] = LoadResource("Hearly.Sounds.PopClose.wav"),
    };
    private static long _lastPop = long.MinValue / 2;

    /// <summary>Plays the pop unless one played within <see cref="PopSpacing"/>. Returns true when it played.</summary>
    internal static bool Pop(PopKind kind)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (now - _lastPop < System.Diagnostics.Stopwatch.Frequency * PopSpacing.TotalSeconds) return false;
        if (now - _lastClick < System.Diagnostics.Stopwatch.Frequency * ClickHidesPop.TotalSeconds) { SoundTiming.Mark("pop-skipped-after-click"); return false; }
        _lastPop = now;
        SoundTiming.Mark(kind == PopKind.Open ? "pop-open" : "pop-close");
        try { Pops[kind]?.Play(); }
        catch (Exception) { /* no audio device: stay silent */ }
        return true;
    }

    private static SoundPlayer? LoadResource(string name)
    {
        try
        {
            using var stream = typeof(HearlySounds).Assembly.GetManifestResourceStream(name);
            if (stream is null) return null;
            var wav = new byte[stream.Length];
            stream.ReadExactly(wav);
            ApplyGain(wav, PopGainDb);
            return Load(wav);
        }
        catch (Exception) { return null; }
    }

    // Scales the 16-bit samples of a PCM WAV in place.
    private static void ApplyGain(byte[] wav, double db)
    {
        double gain = Math.Pow(10, db / 20);
        int chunk = 12;
        while (chunk + 8 <= wav.Length && !(wav[chunk] == 'd' && wav[chunk + 1] == 'a' && wav[chunk + 2] == 't' && wav[chunk + 3] == 'a'))
            chunk += 8 + BitConverter.ToInt32(wav, chunk + 4);
        if (chunk + 8 > wav.Length) return;
        int start = chunk + 8, end = Math.Min(wav.Length, start + BitConverter.ToInt32(wav, chunk + 4));
        for (int i = start; i + 1 < end; i += 2)
        {
            int v = (int)Math.Round(BitConverter.ToInt16(wav, i) * gain);
            BitConverter.TryWriteBytes(wav.AsSpan(i, 2), (short)Math.Clamp(v, short.MinValue, short.MaxValue));
        }
    }

    private const int Rate = 44100;
    private const double Peak = 0.063; // -24 dBFS

    // Note frequencies (Hz): a bright, airy major-sixth family that matches Hearly's lime accent.
    private const double E6 = 1318.5, Gs6 = 1661.2, B6 = 1975.5, A5 = 880.0, Cs6 = 1108.7, E5 = 659.3;

    private static readonly Dictionary<Cue, SoundPlayer> Players = new()
    {
        // Appear: two soft glass taps rising a fifth, like a breath in.
        [Cue.Appear] = Load(Render(0.30, (E6, 0.000, 0.085, 1.0), (B6, 0.045, 0.090, 0.7))),
        // Listen start: a quick upward pair.
        [Cue.ListenStart] = Load(Render(0.22, (A5, 0.000, 0.055, 0.9), (E6, 0.050, 0.070, 1.0))),
        // Listen stop: the same pair falling, so start and stop are heard as a matched set.
        [Cue.ListenStop] = Load(Render(0.22, (E6, 0.000, 0.055, 1.0), (A5, 0.050, 0.075, 0.9))),
        // Answer ready: a warm three-note chord that blooms and fades.
        [Cue.Answer] = Load(Render(0.55, (E5, 0.000, 0.180, 0.8), (Cs6, 0.030, 0.160, 0.7), (Gs6, 0.060, 0.140, 0.55))),
    };

    internal static void Play(Cue cue)
    {
        try { Players[cue].Play(); }
        catch (Exception) { /* no audio device: stay silent */ }
    }

    /// <summary>Renders one or more decaying sine partials (frequency, start s, decay time-constant s, weight) to a
    /// 16-bit mono WAV, normalised to the quiet peak. A 4 ms raised-cosine attack avoids clicks.</summary>
    internal static byte[] Render(double seconds, params (double Hz, double Start, double Tau, double Weight)[] notes)
    {
        int n = (int)(seconds * Rate);
        var mix = new double[n];
        foreach (var (hz, start, tau, weight) in notes)
        {
            int s0 = (int)(start * Rate);
            for (int i = s0; i < n; i++)
            {
                double t = (i - s0) / (double)Rate;
                double attack = t < 0.004 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.004) : 1;
                double env = attack * Math.Exp(-t / tau);
                // A touch of the second harmonic makes the tone glassy rather than a bare beep.
                mix[i] += weight * env * (Math.Sin(2 * Math.PI * hz * t) + 0.12 * Math.Sin(4 * Math.PI * hz * t));
            }
        }
        // Fade the tail to silence over the last 20 ms.
        int tail = Math.Min(n, Rate / 50);
        for (int i = 0; i < tail; i++) mix[n - 1 - i] *= i / (double)tail;
        double max = mix.Max(Math.Abs);
        var pcm = new short[n];
        for (int i = 0; i < n; i++) pcm[i] = (short)Math.Round(mix[i] / max * Peak * short.MaxValue);

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n * 2);
        foreach (var v in pcm) w.Write(v);
        w.Flush();
        return ms.ToArray();
    }

    private static SoundPlayer Load(byte[] wav)
    {
        var player = new SoundPlayer(new MemoryStream(wav));
        player.Load();
        return player;
    }

    /// <summary>For checks and docs: writes every cue as a .wav file without playing anything.</summary>
    internal static void Export(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var (cue, player) in Players)
        {
            player.Stream!.Position = 0;
            using var f = File.Create(Path.Combine(folder, cue + ".wav"));
            player.Stream.CopyTo(f);
        }
    }
}
