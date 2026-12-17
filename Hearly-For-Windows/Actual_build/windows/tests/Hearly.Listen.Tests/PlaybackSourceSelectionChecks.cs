using Hearly.Listen;

internal static class PlaybackSourceSelectionChecks
{
    internal static void Run(Action<bool, string> verify)
    {
        verify(AudioSessionDiscovery.IsExcludedProcessName("Hearly.App") &&
            AudioSessionDiscovery.IsExcludedProcessName("hearly"), "Hearly output is excluded");
        verify(!AudioSessionDiscovery.IsExcludedProcessName("Spotify") &&
            AudioSessionDiscovery.IsExcludedProcessName("KeePass"), "Media apps use the permission policy while protected apps remain excluded");
        verify(!AudioSessionDiscovery.IsExcludedProcessName("chrome") &&
            !AudioSessionDiscovery.IsExcludedProcessName("ms-teams"), "Learning and meeting applications remain eligible");
        var started = DateTime.UtcNow;
        var chrome = new AudioSource(100, started, "Chrome");
        var teams = new AudioSource(200, started, "Teams");
        var editor = new AudioSource(300, started, "Editor");
        static AudioSessionDiscovery.DetectedSource Playing(AudioSource s) => new(s, true, .5f);
        static AudioSessionDiscovery.DetectedSource Quiet(AudioSource s) => new(s, false, 0);
        var selector = new PlaybackSourceSelector();
        AudioSource? Select(double seconds, int? foreground, params AudioSessionDiscovery.DetectedSource[] sources) =>
            selector.Select(sources, foreground, TimeSpan.FromSeconds(seconds));

        verify(Select(0, editor.ProcessId, Quiet(chrome)) is null, "Silent active app is not selected");
        verify(Select(1, editor.ProcessId, Playing(chrome), Quiet(editor)) == chrome,
            "Playing background app selected over silent foreground app");
        verify(Select(2, teams.ProcessId, Playing(chrome), Playing(teams)) == chrome,
            "Foreground switch does not interrupt current playback");
        verify(Select(3, teams.ProcessId, Quiet(chrome), Playing(teams)) == chrome,
            "Short silence retains source");
        verify(Select(31, teams.ProcessId, Quiet(chrome), Quiet(teams)) == chrome,
            "Candidate resets when its signal disappears");
        verify(Select(32, teams.ProcessId, Quiet(chrome), Playing(teams)) == chrome,
            "Replacement must sustain activity for five seconds");
        verify(Select(36.9, teams.ProcessId, Quiet(chrome), Playing(teams)) == chrome,
            "Replacement is not selected prematurely");
        verify(Select(37, teams.ProcessId, Quiet(chrome), Playing(teams)) == teams,
            "Sustained replacement selected after silence timeout");
        verify(Select(67, editor.ProcessId, Quiet(teams)) is null, "Long silence releases capture source");

        selector.Reset();
        verify(Select(0, editor.ProcessId, Playing(chrome), Playing(teams), Quiet(editor)) == chrome,
            "First audible source wins when the foreground is silent");
        selector.Reset();
        var browserAudio = Playing(chrome) with { RootProcessId = 1234, Peak = .1f };
        verify(Select(0, 1234, Playing(teams), browserAudio) == chrome,
            "Foreground browser matches its audible child and retains the capture PID");
        verify(AudioSessionDiscovery.IsExcludedProcessName("NVIDIA Broadcast"), "Virtual speaker relay cannot steal selection");
        selector.Reset();
        verify(Select(1, teams.ProcessId, Playing(chrome), Playing(teams)) == teams,
            "Playing foreground app resolves ambiguous initial selection");
        verify(Select(2, editor.ProcessId, Playing(chrome)) == chrome,
            "Closed current source releases selection immediately");
        var restarted = chrome with { StartedUtc = started.AddSeconds(1) };
        verify(Select(3, editor.ProcessId, Quiet(restarted)) is null,
            "Reused PID does not retain stale selection");
        verify(Select(4, editor.ProcessId, Playing(restarted)) == restarted,
            "Restarted app can become a new source");
        selector.Reset();
        selector.Reset();
        verify(Select(0, chrome.ProcessId, Playing(chrome)) == chrome, "Lecture starts in the foreground");
        verify(selector.Select([Playing(teams)], teams.ProcessId, TimeSpan.FromSeconds(2), holdVerifiedCurrent: true) == chrome,
            "Missing audio session does not switch away from a verified lecture during a pause");
        verify(selector.Select([Playing(teams)], teams.ProcessId, TimeSpan.FromSeconds(30), holdVerifiedCurrent: false) == teams,
            "With no permission or grace hold, the missing source is released immediately");
        selector.Reset();

        var spotify = new AudioSource(400, started, "Spotify");
        verify(Select(0, chrome.ProcessId, Playing(chrome), Playing(spotify)) == chrome,
            "Chrome starts as the selected lecture");
        verify(selector.Select([Quiet(chrome), Playing(spotify)], spotify.ProcessId, TimeSpan.FromSeconds(3),
            holdVerifiedCurrent: true, currentHasNoVoice: true, keepTranscribedSource: true) == chrome &&
            selector.Select([Playing(spotify)], spotify.ProcessId, TimeSpan.FromSeconds(5),
                holdVerifiedCurrent: true, currentHasNoVoice: true, keepTranscribedSource: true) == chrome,
            "Foreground Spotify cannot interrupt a transcribed lecture through short pauses");
        verify(selector.Select([Playing(spotify)], spotify.ProcessId, TimeSpan.FromSeconds(30)) == spotify,
            "Spotify is eligible after the verified lecture hold ends");

        var brave = new AudioSource(500, started, "Brave renderer");
        const int braveWindow = 501;
        var braveAudio = Playing(brave) with { RootProcessId = braveWindow };
        selector.Reset();
        verify(Select(0, spotify.ProcessId, Playing(spotify)) == spotify, "Spotify is the original source");
        verify(selector.Select([braveAudio], braveWindow, TimeSpan.FromMilliseconds(100), true) == spotify,
            "One audible foreground sample does not end the grace hold");
        verify(selector.Select([Quiet(spotify), braveAudio], braveWindow, TimeSpan.FromMilliseconds(849), true) == spotify,
            "Handoff waits for sustained foreground playback");
        verify(selector.Select([Quiet(spotify), braveAudio], braveWindow, TimeSpan.FromMilliseconds(850), true) == brave,
            "A foreground Brave lecture takes over in the grace period");

        selector.Reset();
        Select(0, spotify.ProcessId, Playing(spotify));
        verify(selector.Select([Playing(spotify), braveAudio], braveWindow, TimeSpan.FromSeconds(2), true) == spotify,
            "An audible source with ongoing speech is not interrupted just by focus");
        selector.Select([Playing(spotify), braveAudio], braveWindow, TimeSpan.FromSeconds(3), true, currentHasNoVoice: true);
        verify(selector.Select([Playing(spotify), braveAudio], braveWindow, TimeSpan.FromSeconds(4), true, currentHasNoVoice: true) == brave,
            "A Brave lecture takes over from audible playback without detected voice");

        selector.Reset();
        Select(0, spotify.ProcessId, Playing(spotify));
        selector.Select([braveAudio], braveWindow, TimeSpan.FromMilliseconds(100), true);
        verify(selector.Select([braveAudio], editor.ProcessId, TimeSpan.FromMilliseconds(900), true) == spotify,
            "Losing foreground resets the handoff and background playback does not steal the source");
        verify(selector.Select([braveAudio], braveWindow, TimeSpan.FromSeconds(1), true) == spotify,
            "Returning focus starts a fresh handoff confirmation");
        verify(selector.Select([Quiet(spotify)], braveWindow, TimeSpan.FromSeconds(2), true) == spotify,
            "A pinned or unapproved contender filtered by the app cannot take over");

        selector.Reset();

        var hold = new PlaybackSpeechHold(TimeSpan.Zero);
        var spoken = new SpeechActivitySnapshot(true, true, 1, 0, 0, 0, 0);
        var quiet = spoken with { InSpeech = false, CompletedSpans = 1 };
        verify(hold.Remaining(TimeSpan.FromSeconds(5), spoken) == TimeSpan.FromSeconds(30),
            "Detected speech starts a fresh 30-second hold");
        verify(hold.Remaining(TimeSpan.FromSeconds(7), quiet) == TimeSpan.FromSeconds(28),
            "Two seconds with no voice keeps the capture");
        verify(hold.Remaining(TimeSpan.FromSeconds(10), quiet) == TimeSpan.FromSeconds(25),
            "Five seconds with no voice keeps the capture");
        verify(hold.Remaining(TimeSpan.FromSeconds(35) - TimeSpan.FromTicks(1), quiet) == TimeSpan.FromTicks(1),
            "Capture is held until the 30-second boundary");
        verify(hold.Remaining(TimeSpan.FromSeconds(35), quiet) == TimeSpan.Zero,
            "30 seconds without detected speech releases the capture");
        verify(hold.Remaining(TimeSpan.FromSeconds(36), spoken with { StartedSpans = 2 }) == TimeSpan.FromSeconds(30),
            "Renewed speech restarts the hold");
        var activeSpeech = spoken with { StartedSpans = 2, AnalyzedPackets = 4 };
        verify(hold.Remaining(TimeSpan.FromSeconds(60), activeSpeech) == TimeSpan.FromSeconds(30),
            "Fresh analyzed audio extends an ongoing speech span");
        verify(hold.Remaining(TimeSpan.FromSeconds(90), activeSpeech) == TimeSpan.Zero,
            "A stale in-speech flag cannot hold capture when audio packets stop");

        verify(Select(5, editor.ProcessId, Quiet(restarted)) is null,
            "Pause/reset clears source and old timers");
    }
}
