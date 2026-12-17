using Hearly.Listen;
using Forms = System.Windows.Forms;

namespace Hearly.App;

public partial class App
{
    private readonly HashSet<(int Pid, DateTime Started)> _speechIdleSources = [];
    private PlaybackSpeechHold? _playbackSpeechHold;
    private TimeSpan _speechHoldRemaining;
    private long _activePlaybackStartedTick;
    private CaptureApp? _preferredPlaybackApp;
    private CaptureApp[] _playingApprovedApps = [];
    private Forms.ToolStripMenuItem? _trayAudioSource, _trayScreenSource, _traySourcePicker;

    private (AudioSessionDiscovery.DetectedSource[] Eligible, bool HoldCurrent, bool CurrentHasNoVoice,
        bool KeepTranscribedSource) SelectablePlayback(
        IReadOnlyList<ResolvedPlaybackSource> resolved, TimeSpan now)
    {
        var approved = resolved.Where(entry => AllowsCapture(entry.App?.Id)).ToArray();
        _playingApprovedApps = approved.Where(entry => entry.Detected.HasSignal)
            .Select(entry => entry.App!).DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        _speechIdleSources.RemoveWhere(key => !approved.Any(entry =>
            entry.Detected.HasSignal && (entry.Detected.Source.ProcessId, entry.Detected.Source.StartedUtc) == key));

        bool hold = false;
        bool currentHasNoVoice = false;
        bool keepTranscribedSource = false;
        if (_activeCaptureApp is { } active && AllowsCapture(active.Id) && MatchesPlaybackPreference(active)
            && _backgroundMonitors.Values.FirstOrDefault() is { } monitor && !monitor.Completion.IsCompleted
            && _playbackSpeechHold is { } speechHold)
        {
            var speech = monitor.ReadSpeechSnapshot();
            currentHasNoVoice = speech is { Ready: true, InSpeech: false };
            _speechHoldRemaining = speechHold.Remaining(now, speech);
            var receipt = _backgroundTranscription?.LatestSaved;
            keepTranscribedSource = receipt?.Row.CaptureSessionId == monitor.CaptureSessionId;
            if (_playingApprovedApps.Any(app => !string.Equals(app.Id, active.Id, StringComparison.OrdinalIgnoreCase)))
            {
                // Music can trigger the voice detector. With a competing app, require eventual transcript output.
                long lastConfirmed = keepTranscribedSource ? receipt!.SavedAtTick : _activePlaybackStartedTick;
                var evidenceRemaining = PlaybackSpeechHold.Duration -
                    TimeSpan.FromMilliseconds(Environment.TickCount64 - lastConfirmed);
                if (evidenceRemaining < _speechHoldRemaining)
                    _speechHoldRemaining = evidenceRemaining < TimeSpan.Zero ? TimeSpan.Zero : evidenceRemaining;
            }
            var key = (monitor.Source.ProcessId, monitor.Source.StartedUtc);
            if (_speechHoldRemaining == TimeSpan.Zero)
                _speechIdleSources.Add(key);
            else
                hold = approved.Any(entry => entry.Detected.Source == monitor.Source)
                    || CaptureAppInventory.Resolve(monitor.Source) is { } live
                    && string.Equals(live.Id, active.Id, StringComparison.OrdinalIgnoreCase);
        }

        var eligible = approved.Where(entry => MatchesPlaybackPreference(entry.App!))
            .Select(entry => entry.Detected)
            .Where(entry => !_failedCaptureSources.Contains((entry.Source.ProcessId, entry.Source.StartedUtc))
                && !_speechIdleSources.Contains((entry.Source.ProcessId, entry.Source.StartedUtc))).ToArray();
        // Once the speech hold ends, the old source cannot carry over into another selection.
        if (!hold && _backgroundMonitors.Count > 0) _playbackSelector.Reset();
        return (eligible, hold, currentHasNoVoice, hold && keepTranscribedSource);
    }

    private bool MatchesPlaybackPreference(CaptureApp app) => _preferredPlaybackApp is null ||
        string.Equals(app.Id, _preferredPlaybackApp.Id, StringComparison.OrdinalIgnoreCase);

    private void AddPlaybackTrayItems()
    {
        if (_menu is null) return;
        _trayAudioSource = new Forms.ToolStripMenuItem("Audio: waiting") { Enabled = false };
        _trayScreenSource = new Forms.ToolStripMenuItem("Auto screenshots: off") { Enabled = false };
        _traySourcePicker = new Forms.ToolStripMenuItem("Listen only to");
        _traySourcePicker.DropDownItems.Add("Automatic");
        _traySourcePicker.DropDownOpening += (_, _) => RefreshPlaybackTrayChoices();
        _menu.Items.Add(_trayAudioSource);
        _menu.Items.Add(_trayScreenSource);
        _menu.Items.Add(_traySourcePicker);
    }

    private void RefreshPlaybackTrayChoices()
    {
        if (_traySourcePicker is not { } picker) return;
        var previous = picker.DropDownItems.Cast<Forms.ToolStripItem>().ToArray();
        picker.DropDownItems.Clear();
        foreach (var item in previous) item.Dispose();
        picker.DropDownItems.Add(new Forms.ToolStripMenuItem("Automatic", null, (_, _) => PreferPlaybackApp(null))
            { Checked = _preferredPlaybackApp is null });
        var playing = _activeCaptureApp is { } active && _capturePermissions?.Allows(active.Id) == true
            ? _playingApprovedApps.Append(active)
            : _playingApprovedApps.AsEnumerable();
        var apps = _preferredPlaybackApp is { } preferred
            ? playing.Append(preferred)
            : playing;
        foreach (var app in apps.DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase).OrderBy(app => app.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            picker.DropDownItems.Add(new Forms.ToolStripMenuItem(app.DisplayName.Replace("&", "&&"),
                null, (_, _) => PreferPlaybackApp(app)) { Checked = _preferredPlaybackApp is not null && MatchesPlaybackPreference(app) });
        if (picker.DropDownItems.Count == 1)
            picker.DropDownItems.Add(new Forms.ToolStripMenuItem("No approved apps playing") { Enabled = false });
    }

    private void PreferPlaybackApp(CaptureApp? app)
    {
        if (app is not null && _capturePermissions?.Allows(app.Id) != true) return;
        _preferredPlaybackApp = app;
        _speechIdleSources.Clear();
        if (_activeCaptureApp is { } active && !MatchesPlaybackPreference(active)) InterruptAutomaticCapture();
        PollAudioSources(null, EventArgs.Empty);
    }

    private string AutomaticScreenshotLabel => _automaticScreenStatus switch
    {
        ScreenWindowStatus.WindowAmbiguous => "skipped (multiple windows)",
        ScreenWindowStatus.WindowUnavailable => "unavailable",
        ScreenWindowStatus.Ready when _automaticScreenHistory.IsLowOnArchiveSpace => "saving paused (low disk space)",
        ScreenWindowStatus.Ready when _screenFrameVerified && _screenWindowTarget is { } target => target.App.DisplayName,
        _ when _activeCaptureApp is null => "off",
        _ => _screenAudioMonitor is null ? "waiting for transcript" : "checking window"
    };
}

