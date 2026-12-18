using System.Diagnostics;
using Hearly.Listen;
using Hearly.Retrieval;

namespace Hearly.App;

public partial class App
{
    private sealed record QuestionInput(Guid Id, DateTimeOffset Cutoff, long Began, QuestionContext? Foreground,
        SessionAudioMonitor? Monitor, CaptureApp? Playback, ScreenWindowTarget? PlaybackWindow, string? PlaybackCaption,
        string? ForegroundCaption, bool AmbiguousPlayback, bool AmbiguousWindow, bool UploadEnabled,
        DateTimeOffset? ProcessedThrough, bool SpeechPending, bool SpeechGap);

    private QuestionInput SnapshotQuestion(QuestionContext? context)
    {
        long began = Stopwatch.GetTimestamp();
        var cutoff = CaptureClock.FromQpcTicks(Stopwatch.GetElapsedTime(0, began).Ticks);
        var monitors = _backgroundMonitors.Values.Where(item => !item.Completion.IsCompleted).Take(2).ToArray();
        var monitor = monitors.Length == 1 && AllowsCapture(_activeCaptureApp?.Id) ? monitors[0] : null;
        var playback = monitor is null ? null : _activeCaptureApp;
        var foreground = context?.ScreenTarget;
        var playbackWindow = monitor is not null && ReferenceEquals(_screenAudioMonitor, monitor) ? _screenWindowTarget : null;
        bool ambiguousWindow = monitor is not null && ReferenceEquals(_screenAudioMonitor, monitor) &&
            _automaticScreenStatus == ScreenWindowStatus.WindowAmbiguous;
        if (playbackWindow is null && !ambiguousWindow && monitor is not null && foreground?.App.Id == playback?.Id &&
            foreground?.BelongsTo(monitor.Source) == true)
            playbackWindow = foreground;

        var processed = _backgroundTranscription?.LatestProcessed;
        var queued = _backgroundTranscription?.LatestQueued;
        var finished = _backgroundTranscription?.LatestFinished;
        DateTimeOffset? through = monitor is not null && processed?.Session == monitor.CaptureSessionId ? processed.EndUtc : null;
        DateTimeOffset? finishedThrough = monitor is not null && finished?.Session == monitor.CaptureSessionId ? finished.EndUtc : null;
        bool pending = monitor is not null &&
            (monitor.ReadSpeechSnapshot() is { Ready: true, InSpeech: true } speech &&
                Environment.TickCount64 - speech.LastAnalyzedTick is >= 0 and < 1500 ||
            queued?.Session == monitor.CaptureSessionId && (finishedThrough is null || queued.EndUtc > finishedThrough));
        bool gap = finishedThrough > CurrentQuestionEvidence.WindowStart(cutoff) && (through is null || finishedThrough > through);
        return new(Guid.NewGuid(), cutoff, began, context, monitor, playback, playbackWindow,
            playbackWindow?.ReadBrowserCaption(), foreground?.ReadBrowserCaption(), monitors.Length > 1,
            ambiguousWindow, _settings.AllowVisualUploads, through, pending, gap);
    }

    private async Task<CurrentQuestionEvidence> ReadCurrentQuestionAsync(string question, EvidencePath path,
        bool explicitScreen, QuestionInput input, bool providerConfigured, CancellationToken token)
    {
        var target = explicitScreen ? input.Foreground?.ScreenTarget : input.PlaybackWindow;
        bool playbackMatches = !explicitScreen || target is not null && target == input.PlaybackWindow ||
            target is null && input.Foreground is null;
        var app = playbackMatches && input.Playback is { } playback ? playback : target?.App;
        Guid? session = playbackMatches ? input.Monitor?.CaptureSessionId : null;
        var source = app is null ? null : new CurrentQuestionSource(app.Id, session);
        bool blocked = session.HasValue && !AllowsCapture(app?.Id);
        var rows = session.HasValue && !blocked ? await Task.Run(() =>
            _transcriptStore.ReadRecent(token), token) : [];
        var transcript = CurrentQuestionEvidence.SelectTranscript(source, input.Cutoff, ScreenExpiryNow(), rows,
            session.HasValue ? input.ProcessedThrough : null, session.HasValue && input.SpeechPending,
            ambiguous: !explicitScreen && input.AmbiguousPlayback, blocked: blocked,
            processingGap: session.HasValue && input.SpeechGap);

        CurrentScreenshot screenshot;
        if (path == EvidencePath.TranscriptOnly) screenshot = new("not_requested", null);
        else if (!input.UploadEnabled || !_settings.AllowVisualUploads) screenshot = new("unavailable", "blocked");
        else if (!providerConfigured) screenshot = new("unavailable", "provider_unavailable");
        else if (!explicitScreen && (input.AmbiguousPlayback || input.AmbiguousWindow)) screenshot = new("ambiguous", "ambiguous_source");
        else if (target is null) screenshot = new("unavailable", "no_target");
        else
        {
            var caption = explicitScreen ? input.ForegroundCaption : input.PlaybackCaption;
            var context = input.Foreground is { } original ? original with { ScreenTarget = target } :
                new QuestionContext(target.Handle, target.Owner.ProcessId, target.App.DisplayName, "", input.Cutoff) { ScreenTarget = target };
            screenshot = await ReadCurrentScreenshotAsync(context, caption, explicitScreen ? null : input.Monitor?.Source,
                () => _settings.AllowVisualUploads && (explicitScreen || AllowsCapture(target.App.Id)), token,
                () => explicitScreen || input.Monitor is not null && _backgroundMonitors.Values.Contains(input.Monitor) &&
                    !input.Monitor.Completion.IsCompleted);
        }

        // A permission change while acquiring the frame also invalidates speech from that source.
        if (session.HasValue && !AllowsCapture(app?.Id))
            transcript = new([], "unavailable", "blocked", null, null);
        return new(input.Id, question, input.Cutoff, source, transcript, screenshot);
    }

    internal async Task<CurrentScreenshot> ReadCurrentScreenshotAsync(QuestionContext context, string? browserCaption,
        AudioSource? playback, Func<bool> allowed, CancellationToken token, Func<bool>? sameSource = null)
    {
        if (context.ScreenTarget is not { } target) return new("unavailable", "no_target");
        if (!allowed()) return new("unavailable", "blocked");
        bool TargetUnchanged() => sameSource?.Invoke() != false && target.IsValid() && (browserCaption is null ||
            browserCaption.Length > 0 && target.ReadBrowserCaption() == browserCaption);
        if (!TargetUnchanged()) return new("stale", "target_changed");
        if (playback is not null)
        {
            ScreenWindowResolution resolved;
            try
            {
                resolved = await Task.Run(() => ScreenWindowTarget.ResolveAutomatic(playback, target.App,
                    verifyKnownBrowserTab: true), token).WaitAsync(TimeSpan.FromSeconds(3), token);
            }
            catch (TimeoutException) { return new("unavailable", "target_timeout"); }
            if (resolved.Status == ScreenWindowStatus.WindowAmbiguous) return new("ambiguous", "ambiguous_source");
            if (resolved.Target != target) return new("stale", "target_changed");
        }
        if (!allowed()) return new("unavailable", "blocked");
        if (!TargetUnchanged()) return new("stale", "target_changed");

        var frame = await CaptureExplicitScreenAsync(context, token);
        if (frame is null) return new("unavailable", "capture_unavailable");
        byte[]? png = null;
        bool transferred = false;
        try
        {
            if (!TargetUnchanged()) return new("stale", "target_changed");
            png = await Task.Run(() => ScreenQuestionModels.PrepareCurrentPng(frame), token);
            if (!allowed()) return new("unavailable", "blocked");
            if (!TargetUnchanged()) return new("stale", "target_changed");
            token.ThrowIfCancellationRequested();
            if (!frame.HasPixels) return new("unavailable", "expired");
            if (png is null) return new("unavailable", "oversized");
            var image = new ScreenModelImage(frame, true, png);
            transferred = true;
            return new("available", null, image);
        }
        catch (ObjectDisposedException) when (!frame.HasPixels) { return new("unavailable", "expired"); }
        finally
        {
            if (!transferred)
            {
                frame.Dispose();
                if (png is not null) Array.Clear(png);
            }
        }
    }
}
