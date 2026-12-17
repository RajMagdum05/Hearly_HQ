using System.Diagnostics;
using Hearly.Listen;

namespace Hearly.App;

public partial class App
{
    private SessionAudioMonitor? _screenAudioMonitor;
    private CancellationTokenSource? _automaticScreenCancellation;
    private ScreenWindowStatus? _automaticScreenStatus;
    private bool _screenFrameVerified;
    private ScreenWindowTarget? _screenWindowTarget;
    private WindowsGraphicsWindowCapture.Session? _automaticWindowCapture;
    private ScreenInputSignals? _screenInputSignals;
    private readonly ScreenCandidateSchedule _screenSchedule = new();
    private bool _confirmingScreenFrames;

    internal event Action<AutomaticScreenObservation, WindowFrame>? AutomaticScreenObserved;

    private bool IsCurrentScreenSource(SessionAudioMonitor monitor, string appId) =>
        ReferenceEquals(_screenAudioMonitor, monitor) && !monitor.Completion.IsCompleted && AllowsCapture(appId);

    private bool HasRecentScreenTranscript(SessionAudioMonitor monitor, string appId) =>
        _backgroundTranscription?.LatestSaved?.AllowsScreen(monitor.CaptureSessionId, appId,
            ScreenExpiryNow(), Environment.TickCount64) == true;

    private bool CanSampleScreen(SessionAudioMonitor monitor, string appId) =>
        HasRecentScreenTranscript(monitor, appId) ||
        _backgroundTranscription?.LatestSaved?.CanSampleOngoingSpeech(monitor.CaptureSessionId, appId,
            monitor.ReadSpeechSnapshot(), Environment.TickCount64) == true;

    private async void ConfirmScreenFrames(BackgroundTranscriptPipeline pipeline, SessionAudioMonitor monitor, string appId)
    {
        if (_confirmingScreenFrames || _automaticScreenCancellation is not null || !pipeline.HasScreenIntervals) return;
        var intervals = pipeline.TakeScreenIntervals();
        var cancellation = pipeline.StopToken;
        _confirmingScreenFrames = true;
        try
        {
            var confirmed = await Task.Run(() => _automaticScreenHistory.Confirm(intervals, cancellation));
            if (!cancellation.IsCancellationRequested && ReferenceEquals(pipeline, _backgroundTranscription) &&
                !monitor.Completion.IsCompleted && AllowsCapture(appId))
                foreach (var frame in confirmed) _screenOcr?.Enqueue(frame);
        }
        finally { _confirmingScreenFrames = false; }
    }

    private void UpdateAutomaticScreenCapture(SessionAudioMonitor monitor)
    {
        if (_activeCaptureApp is { } app && AllowsCapture(app.Id) && _backgroundTranscription is { } pipeline)
        {
            ConfirmScreenFrames(pipeline, monitor, app.Id);
            if (CanSampleScreen(monitor, app.Id))
            {
                StartAutomaticScreenCapture(monitor);
                return;
            }
        }
        if (_screenAudioMonitor is not null && _automaticScreenCancellation is null)
            StopAutomaticScreenCapture(discardPending: false);
    }

    private async void StartAutomaticScreenCapture(SessionAudioMonitor monitor)
    {
        if (_activeCaptureApp is not { } app || !AllowsCapture(app.Id) || monitor.Completion.IsCompleted) return;
        if (!ReferenceEquals(_screenAudioMonitor, monitor))
        {
            if (_screenAudioMonitor is not null) StopAutomaticScreenCapture();
            _screenAudioMonitor = monitor;
        }
        if (_confirmingScreenFrames || _automaticScreenCancellation is not null ||
            _screenSchedule.TryTake(Environment.TickCount64) is not { } reason) return;
        long began = Stopwatch.GetTimestamp();
        using var cancellation = new CancellationTokenSource();
        _automaticScreenCancellation = cancellation;
        var capture = _automaticWindowCapture;
        try
        {
            var resolution = await Task.Run(() => ScreenWindowTarget.ResolveAutomatic(monitor.Source, app), cancellation.Token);
            if (cancellation.IsCancellationRequested || !IsCurrentScreenSource(monitor, app.Id) ||
                !CanSampleScreen(monitor, app.Id)) return;
            _automaticScreenStatus = resolution.Status;
            if (resolution.Target != _screenWindowTarget)
            {
                _screenFrameVerified = false;
                _automaticWindowCapture = null;
                capture?.Dispose();
                capture = null;
                _screenInputSignals?.Dispose();
                _screenInputSignals = null;
                _screenWindowTarget = resolution.Target;
            }
            if (resolution.Target is not { } target) return;

            _screenInputSignals ??= new ScreenInputSignals(target.Handle,
                input => _screenSchedule.NotifyInput(input, Environment.TickCount64));
            if (capture is not null && !capture.IsAvailable)
            {
                _screenFrameVerified = false;
                capture.Dispose();
                capture = null;
                _automaticWindowCapture = null;
            }
            capture ??= WindowsGraphicsWindowCapture.Open(target);
            _automaticWindowCapture = capture;
            using var frame = capture is null ? null : await capture.CaptureAsync(cancellation.Token);
            if (cancellation.IsCancellationRequested || !IsCurrentScreenSource(monitor, app.Id) ||
                !CanSampleScreen(monitor, app.Id)) return;
            if (frame is null)
            {
                if (capture?.IsAvailable != true || !_screenFrameVerified)
                    _automaticScreenStatus = ScreenWindowStatus.WindowUnavailable;
                return;
            }

            if (resolution.UsesTabEvidence)
            {
                var current = await Task.Run(() => ScreenWindowTarget.ResolveAutomatic(monitor.Source, app), cancellation.Token);
                if (current.Target != target || cancellation.IsCancellationRequested ||
                    !IsCurrentScreenSource(monitor, app.Id) || !CanSampleScreen(monitor, app.Id))
                    return;
            }

            _screenFrameVerified = true;
            var observation = new AutomaticScreenObservation(frame.Id, monitor.CaptureSessionId, monitor.Source,
                frame.Target, frame.Width, frame.Height, frame.CapturedAt, reason, Stopwatch.GetElapsedTime(began));
            bool awaitingTranscript = !HasRecentScreenTranscript(monitor, app.Id);
            var retained = await Task.Run(() => _automaticScreenHistory.Keep(observation, frame, cancellation.Token, awaitingTranscript));
            if (cancellation.IsCancellationRequested || !IsCurrentScreenSource(monitor, app.Id)) return;
            if (retained && !awaitingTranscript) _screenOcr?.Enqueue(observation);
            AutomaticScreenObserved?.Invoke(observation, frame);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally
        {
            if (!ReferenceEquals(capture, _automaticWindowCapture)) capture?.Dispose();
            if (ReferenceEquals(_automaticScreenCancellation, cancellation)) _automaticScreenCancellation = null;
        }
    }

    private void StopAutomaticScreenCapture(bool discardPending = true)
    {
        _screenAudioMonitor = null;
        _automaticScreenStatus = null;
        _screenFrameVerified = false;
        _screenWindowTarget = null;
        _screenInputSignals?.Dispose();
        _screenInputSignals = null;
        _screenSchedule.Reset();
        var cancellation = _automaticScreenCancellation;
        _automaticScreenCancellation = null;
        var capture = _automaticWindowCapture;
        _automaticWindowCapture = null;
        if (cancellation is null) capture?.Dispose();
        else cancellation.Cancel();
        if (discardPending) _automaticScreenHistory.DiscardPending();
    }

    internal Task<ScreenEvidence> ReadScreenEvidenceAsync(string question, CancellationToken cancellation)
    {
        var allowed = _capturePermissions?.List([]).Where(entry => entry.Permission == CapturePermission.Allowed)
            .Select(entry => entry.App.Id).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new(StringComparer.OrdinalIgnoreCase);
        return Task.Run(() => ScreenEvidenceFinder.Find(question, ScreenExpiryNow(), _transcriptStore.ReadRecent(),
            _screenTextIndex?.Read() ?? [], _automaticScreenHistory.Read(), allowed.Contains), cancellation);
    }

    internal async Task<WindowFrame?> CaptureExplicitScreenAsync(QuestionContext? question, CancellationToken cancellation)
    {
        if (question?.ScreenTarget is not { } target || _windowsLocked || _windowsSuspended || _quitRequested) return null;
        var frame = await WindowsGraphicsWindowCapture.CaptureAsync(target, cancellation);
        if (!_windowsLocked && !_windowsSuspended && !_quitRequested && !cancellation.IsCancellationRequested &&
            frame?.ArmExpiry(ScreenExpiryNow, AutomaticScreenHistory.Lifetime) == true)
            return frame;
        frame?.Dispose();
        cancellation.ThrowIfCancellationRequested();
        return null;
    }
}

internal sealed record AutomaticScreenObservation(Guid FrameId, Guid CaptureSessionId, AudioSource Source,
    ScreenWindowTarget Target, int Width, int Height, DateTimeOffset CapturedAt, ScreenCaptureReason Reason,
    TimeSpan CheckDuration);
