using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Hearly.Audio;

public enum WakeCommand { None, Show, Listen }

/// <summary>
/// The spoken wake phrases and the matcher that maps a recognised phrase to a command.
/// "Hearly" is not a dictionary word and the recogniser often hears it as "yearly", so that is accepted too.
/// Measured: adding more sound-alikes ("early", "hurley", "hear lee") made them compete with each other and
/// lowered recall, so the list is kept to these two.
/// </summary>
public static class WakePhrases
{
    private static readonly string[] BaseNames = ["hearly", "yearly"];
    private static readonly string[] Names = BaseNames.Concat(BaseNames.Select(n => "hey " + n)).ToArray();
    private const string ListenSuffix = " listen";

    /// <summary>Every phrase the wake grammar accepts.</summary>
    public static IReadOnlyList<string> All { get; } = Names.Concat(Names.Select(n => n + ListenSuffix)).ToArray();

    public static WakeCommand Match(string? text)
    {
        var phrase = string.Join(' ', (text ?? "").ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (phrase.EndsWith(ListenSuffix, StringComparison.Ordinal) &&
            Names.Contains(phrase[..^ListenSuffix.Length])) return WakeCommand.Listen;
        return Names.Contains(phrase) ? WakeCommand.Show : WakeCommand.None;
    }

    // Spellings Whisper produces for "Hearly". A free transcriber does not compete between these the way the
    // SAPI grammar did, so the list can be wider here.
    private static readonly HashSet<string> LooseNames =
        ["hearly", "yearly", "early", "hurley", "hurly", "hearley", "herly", "hirley", "heartly", "hurlee", "hearlie", "healy", "herely"];
    private static readonly HashSet<string> LooseTwoWordNames = ["hear lee", "here lee", "her lee", "hear ly", "her ly"];
    private static readonly HashSet<string> Greetings = ["hey", "hi", "hay", "a", "oh", "okay", "ok", "yeah"];
    // How Whisper wrote "Hearly" in RAjj's real "Hey Hearly listen" attempts ("Hey, here, listen.", "Hey, you're
    // listening.", "Hey, you're really listening."). Accepted only inside the full greeting + name + listen frame.
    private static readonly HashSet<string> FrameNames = ["here", "hear", "youre", "your", "really", "youre really"];

    /// <summary>
    /// Matches a free transcript (from the Whisper check) of a whole short utterance: an optional greeting,
    /// a Hearly sound-alike and an optional "listen". Anything else in the utterance means it was not a wake.
    /// <paramref name="wakeGrammarLeaning"/>: SAPI also put the utterance on the wake grammar (below the confidence
    /// bar). Only then is Whisper's "here" / "hear" alone taken as "Hearly": both engines must lean the same way.
    /// </summary>
    public static WakeCommand MatchLoose(string? text, bool wakeGrammarLeaning = false)
    {
        var words = Words(text);
        bool greeted = false;
        for (int i = 0; i < 2 && words.Count > 1 && Greetings.Contains(words[0]); i++) { words.RemoveAt(0); greeted = true; }
        bool listen = words.Count > 1 && words[^1] is "listen" or "listening" or "lesson";
        if (listen) words.RemoveAt(words.Count - 1);
        var middle = string.Join(' ', words);
        bool name = words.Count switch
        {
            1 => LooseNames.Contains(middle) || (wakeGrammarLeaning && middle is "here" or "hear"),
            2 => LooseTwoWordNames.Contains(middle),
            _ => false
        } || (greeted && listen && FrameNames.Contains(middle));
        return !name ? WakeCommand.None : listen ? WakeCommand.Listen : WakeCommand.Show;
    }

    // Spellings that only ever mean the made-up name. "early", "yearly", "here" and "hear" are real words, so they
    // count as "Hearly" in front of more speech only after a greeting ("Hey early, what's…" yes; "Early in the…" no).
    private static readonly HashSet<string> StrongNames =
        ["hearly", "hurley", "hurly", "hearley", "herly", "hirley", "heartly", "hurlee", "hearlie", "herely"];

    /// <summary>
    /// Matches the start of a transcript of the wake phrase and what followed it ("Hey Hearly, what's this"):
    /// an optional greeting, a Hearly sound-alike, then nothing (Show) or more speech ("listen" or a question: Listen).
    /// Used after the keyword model fired, so the model and Whisper must both have heard the name.
    /// </summary>
    public static WakeCommand MatchStart(string? text)
    {
        var words = Words(text);
        bool greeted = false;
        for (int i = 0; i < 2 && words.Count > 1 && Greetings.Contains(words[0]); i++) { words.RemoveAt(0); greeted = true; }
        if (words.Count == 0) return WakeCommand.None;
        int nameLength = words.Count > 1 && LooseTwoWordNames.Contains(words[0] + " " + words[1]) ? 2
            : LooseNames.Contains(words[0]) || words[0] is "here" or "hear" ? 1 : 0;
        if (nameLength == 0) return WakeCommand.None;
        var rest = words.Skip(nameLength).ToList();
        if (rest.Count == 0) return WakeCommand.Show;
        if (rest[0] is "listen" or "listening" or "lesson") return WakeCommand.Listen;
        // A question straight after the name. "here" / "hear" never lead a question ("hey, hear me out").
        bool strong = nameLength == 2 || StrongNames.Contains(words[0]) || (greeted && words[0] is not ("here" or "hear"));
        return strong ? WakeCommand.Listen : WakeCommand.None;
    }

    /// <summary>True for an utterance that is only "listen" (said as a separate breath after "Hey Hearly").</summary>
    public static bool IsListenOnly(string? text) => Words(text) is [("listen" or "listening" or "lesson")];

    /// <summary>
    /// Removes a wake phrase the question recording may have caught at its start ("Hey Hearly, listen. What…"),
    /// so it never reaches the question. Text without a Hearly-like name at its start is returned unchanged.
    /// </summary>
    public static string StripLeadingWake(string text)
    {
        var match = Regex.Match(text,
            @"^\s*((?:hey|hi|okay|ok|yeah)[\s,.!]+)?([A-Za-z']+(?:\s+lee)?)\b[\s,.!]*(listen(?:ing)?\b[\s,.!]*)?",
            RegexOptions.IgnoreCase);
        if (!match.Success) return text;
        var name = match.Groups[2].Value.ToLowerInvariant().Replace("'", "");
        // "Early in the lecture…" is a real question: a bare sound-alike is only removed with a greeting or "listen".
        bool framed = match.Groups[1].Success || match.Groups[3].Success || name == "hearly";
        return framed && (LooseNames.Contains(name) || LooseTwoWordNames.Contains(name)) ? text[match.Length..] : text;
    }

    private static List<string> Words(string? text) =>
        Regex.Replace((text ?? "").ToLowerInvariant().Replace("'", "").Replace("’", ""), "[^a-z]+", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
}

/// <summary>
/// Local, offline, two-pass wake word, like Siri's: an always-on keyword model (<see cref="KeywordSpotter"/>,
/// openWakeWord features + a small "Hey Hearly" classifier) is the first pass. As soon as it fires, <see cref="Likely"/>
/// is raised so the capsule pops in at once. The phrase and up to one second of what followed it then go to the
/// <see cref="SecondOpinion"/> (Whisper, the user-voice worker), matched with <see cref="WakePhrases.MatchStart"/>:
/// confirmed gives <see cref="Detected"/> (Show for the name alone, Listen when "listen" or a question followed),
/// otherwise <see cref="Unconfirmed"/> takes the capsule back. The spotter's own microphone stream never touches the
/// background capture pipeline. Events are raised on background threads.
/// </summary>
public sealed class WakeWordListener : IDisposable
{
    private KeywordSpotter? _spotter;
    private HeyHearlyModel? _model;
    private int _checking;
    private long _spotClock;
    private long _preRollFrom = -1;

    public event Action<WakeCommand>? Detected;

    /// <summary>The keyword model fired: show the capsule now (without recording). Followed by
    /// <see cref="Detected"/> or <see cref="Unconfirmed"/>.</summary>
    public event Action? Likely;

    /// <summary>The second check did not confirm a <see cref="Likely"/> wake: take the capsule back.</summary>
    public event Action? Unconfirmed;

    /// <summary>Spots, checks and their timings, for tuning (also written to debug output).</summary>
    public event Action<string>? Heard;

    /// <summary>Second pass: transcribes 16 kHz mono PCM16 of the phrase (the flag asks for the "Hearly" spelling
    /// hint), or returns null when it is busy or unavailable. Without it the keyword model alone decides (Show).</summary>
    public Func<byte[], bool, Task<string?>>? SecondOpinion { get; set; }

    /// <summary>Keyword score needed to fire; null keeps the threshold stored with the model.</summary>
    public float? Threshold { get; set; }

    /// <summary>Digital microphone gain before the keyword model.</summary>
    public float InputGain { get; set; } = 1f;

    /// <summary>The classifier in use (shipped or personalized).</summary>
    public string? ClassifierPath => _model?.ClassifierPath;

    /// <summary>The keyword threshold in use.</summary>
    public float ActiveThreshold => _spotter?.Threshold ?? 0;

    /// <summary>Starts listening on the default microphone. Throws when the model or a microphone is missing.</summary>
    public void Start() => Start(null);

    /// <summary>Starts with a specific classifier (tests); null picks the personalized one when it exists.</summary>
    public void Start(string? classifierPath, bool openMicrophone = true)
    {
        if (_spotter is not null) throw new InvalidOperationException("Wake word listener already started.");
        if (classifierPath is null && !HeyHearlyModel.Installed)
            throw new InvalidOperationException("The wake word model is not installed.");
        var model = new HeyHearlyModel(classifierPath);
        var spotter = new KeywordSpotter(model, Threshold) { InputGain = InputGain };
        spotter.Spotted += OnSpotted;
        spotter.Ready += OnReady;
        spotter.Failed += message => Report("microphone failed: " + message);
        try { if (openMicrophone) spotter.Start(); }
        catch { spotter.Dispose(); throw; }
        _model = model;
        _spotter = spotter;
        Report($"keyword model {Path.GetFileName(Path.GetDirectoryName(model.ClassifierPath))}\\{Path.GetFileName(model.ClassifierPath)} " +
               $"threshold {spotter.Threshold:F2} gain {InputGain:F1}");
    }

    /// <summary>Feeds audio instead of the microphone (tests and benchmarks; start with openMicrophone: false).</summary>
    public void Feed(ReadOnlySpan<short> audio) => _spotter?.Feed(audio);

    /// <summary>
    /// The audio of the last confirmed wake, from just before the phrase to now (at most
    /// <see cref="KeywordSpotter.RingSeconds"/>), to put in front of a question recording so words said straight
    /// after "Hey Hearly" are not lost. The phrase itself is removed from the transcript by
    /// <see cref="WakePhrases.StripLeadingWake"/>. Returns empty when there is none; each wake gives it once.
    /// </summary>
    public byte[] TakePreRoll()
    {
        var spotter = _spotter;
        long at = Interlocked.Exchange(ref _preRollFrom, -1);
        return spotter is null || at < 0 ? [] : spotter.CopySince(at);
    }

    /// <summary>Waits until a running second-pass check has finished (tests).</summary>
    public async Task WaitForChecksAsync()
    {
        while (Volatile.Read(ref _checking) != 0) await Task.Delay(20).ConfigureAwait(false);
    }

    private void OnSpotted(float score)
    {
        _spotClock = Stopwatch.GetTimestamp();
        Report($"spotted {score:F2}");
        if (SecondOpinion is not null) Likely?.Invoke();
    }

    private void OnReady(SpottedAudio spot)
    {
        long from = spot.SpotPosition - (long)(KeywordSpotter.CheckLead.TotalSeconds * HeyHearlyModel.SampleRate);
        if (SecondOpinion is not { } check)
        {
            Interlocked.Exchange(ref _preRollFrom, from);
            Raise(WakeCommand.Show);
            return;
        }
        if (Interlocked.CompareExchange(ref _checking, 1, 0) != 0)
        {
            Report("whisper check skipped (busy)");
            Unconfirmed?.Invoke();
            return;
        }
        var pcm = spot.Pcm;
        var spotClock = _spotClock;
        _ = Task.Run(async () =>
        {
            var clock = Stopwatch.StartNew();
            var command = WakeCommand.None;
            try
            {
                var text = await check(pcm, true).ConfigureAwait(false);
                command = WakePhrases.MatchStart(text);
                Report(text is null ? "whisper check unavailable"
                    : $"whisper: '{text.Trim()}' {clock.ElapsedMilliseconds} ms, spot to decision " +
                      $"{Stopwatch.GetElapsedTime(spotClock).TotalMilliseconds:F0} ms -> {command}");
                if (command != WakeCommand.None)
                {
                    Interlocked.Exchange(ref _preRollFrom, from);
                    Raise(command);
                }
            }
            catch (Exception ex) { Report("whisper check failed: " + ex.Message); }
            finally
            {
                Array.Clear(pcm);
                Volatile.Write(ref _checking, 0);
                if (command == WakeCommand.None) Unconfirmed?.Invoke();
            }
        });
    }

    private void Raise(WakeCommand command)
    {
        if (_spotter is not null) Detected?.Invoke(command);
    }

    private void Report(string line)
    {
        Debug.WriteLine("[Hearly wake] " + line);
        Heard?.Invoke(line);
    }

    public void Dispose()
    {
        var spotter = _spotter;
        _spotter = null;
        spotter?.Dispose();
    }
}
