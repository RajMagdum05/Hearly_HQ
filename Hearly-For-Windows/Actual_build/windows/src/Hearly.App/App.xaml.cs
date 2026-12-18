using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Hearly.Audio;
using Hearly.Companion;
using Hearly.Hotkey;
using Hearly.Listen;
using Hearly.SettingsUi;
using Forms = System.Windows.Forms;

namespace Hearly.App;

public partial class App : System.Windows.Application
{
    private readonly SessionController _session = new();
    private readonly Stopwatch _questionClock = new();
    private DispatcherTimer? _recordingTimer;
    private DispatcherTimer? _hotkeyRetryTimer;
    private DispatcherTimer? _holdTimer;
    private QuestionContext? _questionContext;
    private readonly QuestionGestureController _gesture = new();
    private DispatcherTimer? _tapTimer;
    private System.Threading.Mutex? _instanceMutex;
    private ShowPanelSignal? _showPanelSignal;
    private HearlySettings _settings = new();
    private string? _settingsError;
    private readonly DemoQuestionFlow _demo = new();
    private bool _ownsInstance;
    private MicrophoneCapture? _capture;
    private System.Threading.CancellationTokenSource? _transcriptionRequest;
    private readonly FasterWhisperTranscriber _localSpeech = new();
    private readonly UserVoiceTranscriber _userSpeech = new();
    private readonly Dictionary<(int Pid, DateTime Started), SessionAudioMonitor> _backgroundMonitors = new();
    private readonly HashSet<(int Pid, DateTime Started)> _failedCaptureSources = new();
    private readonly PlaybackSourceSelector _playbackSelector = new();
    private readonly Stopwatch _playbackClock = Stopwatch.StartNew();
    private DispatcherTimer? _backgroundTimer;
    private DispatcherTimer? _sourceDiscoveryTimer;
    private DispatcherTimer? _transcriptExpiryTimer;
    private LocalTranscriptStore _transcriptStore = new(LocalTranscriptStore.DefaultDirectory);
    private BackgroundTranscriptPipeline? _backgroundTranscription;
    private string? _backgroundTranscriptionUnavailable;
    private bool _transcriptCleanupRunning;
    private bool _sourceScanRunning;
    private bool _autoCapturePaused;
    private bool _pauseRequested;
    private bool _sessionBusy, _quitRequested;
    private readonly HearlyTrayIcons _trayIcons = new();
    private bool _trayRecording, _trayListening, _trayCaptureError, _trayQuestionError;
    private GlobalPushToTalk? _pushToTalk;
    private Forms.ToolStripMenuItem? _sessionAction;
    private Forms.ToolStripMenuItem? _stopSession;
    private MainWindow? _panel;
    private Forms.NotifyIcon? _tray;
    private Forms.ContextMenuStrip? _menu;
    private CapsuleVisibilityController? _visibility;
    private WakeWordListener? _wakeWord;
    private byte[]? _wakePreRoll;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains(HotkeyStub.Argument)) { _isHotkeyStub = true; HotkeyStub.Run(this); return; }
        _captureTestProfile = Environment.GetEnvironmentVariable("HEARLY_ISOLATED_STT_TEST") == "1"
            && e.Args.Contains("--capture-acceptance");
        var instanceName = _captureTestProfile ? @"Local\Hearly.Windows.App.CaptureAcceptance" : @"Local\Hearly.Windows.App.Instance";
        _instanceMutex = new System.Threading.Mutex(true, instanceName, out _ownsInstance);
        if (!_ownsInstance) { ShowPanelSignal.Notify(); Shutdown(); return; }
        // A stub left by "Quit Hearly" holds Alt+X; end it before this instance registers the shortcut.
        if (!_captureTestProfile) HotkeyStub.Dismiss();
        _settings = HearlySettings.Load(SettingsPath, out _settingsError);
        InitializeCapturePolicy();
        InitializeScreenHistory();
        if (_captureTestProfile) _transcriptStore = new LocalTranscriptStore(System.IO.Path.Combine(CaptureAcceptanceDirectory, "Transcripts"));
        ClickSounds.Register(() => _settings.PlayClickSounds);
        _panel = new MainWindow(_session);
        MainWindow = _panel;
        _answerNarrator.WarmUp();
        _panel.SetAutomaticCapturePaused(false);
        _panel.ApplyPreferences(_settings);
        _panel.SettingsRequested += OpenSettings;
        _panel.HistoryRequested += OpenCaptureHistory;
        _panel.SettingsSaved += SaveSettings;
        _showPanelSignal = new ShowPanelSignal(() => Dispatcher.BeginInvoke(() => { if (!_quitRequested) ShowPanel(); }));
        _panel.SessionActionRequested += AdvanceSession;
        _panel.StopSessionRequested += StopBackgroundSession;
        _panel.TypeQuestionRequested += OpenTypedQuestion;
        _panel.ShowConversation(_demo);
        _panel.TypedQuestionSubmitted += SubmitTypedQuestion;
        _panel.QuestionCancelled += CancelQuestion;
        _panel.StopVoiceRequested += () => { _gesture.Reset(); FinishQuestion(); };
        _panel.DismissRequested += DismissQuestion;
        _tapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(QuestionGestureController.DoubleTapMilliseconds) };
        _tapTimer.Tick += (_, _) => { _tapTimer.Stop(); ApplyGesture(_gesture.TapElapsed()); };
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(QuestionGestureController.HoldMilliseconds) };
        _holdTimer.Tick += (_, _) => { _holdTimer.Stop(); ApplyGesture(_gesture.HoldElapsed()); };
        _backgroundTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _backgroundTimer.Tick += PollBackgroundAudio;
        _sourceDiscoveryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _sourceDiscoveryTimer.Tick += PollAudioSources;
        _sourceDiscoveryTimer.Start();
        PollAudioSources(null, EventArgs.Empty);
        _transcriptExpiryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _transcriptExpiryTimer.Tick += PurgeExpiredTranscripts;
        _transcriptExpiryTimer.Start();
        PurgeExpiredTranscripts(null, EventArgs.Empty);
        _recordingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _recordingTimer.Tick += PollMicrophone;

        _menu = new Forms.ContextMenuStrip();
        _menu.Items.Add("Open Hearly", null, (_, _) => Dispatcher.Invoke(ShowPanel));
        var languageMenu = new Forms.ToolStripMenuItem("Speech language");
        foreach (var (label, route) in new[] { ("Automatic", SpeechRoute.Automatic), ("English", SpeechRoute.English),
                     ("Hindi / Hinglish", SpeechRoute.HindiHinglish) })
        {
            var item = new Forms.ToolStripMenuItem(label) { Checked = route == SpeechRoute.Automatic };
            item.Click += (_, _) =>
            {
                _localSpeech.Route = route;
                _userSpeech.Route = route;
                foreach (Forms.ToolStripMenuItem option in languageMenu.DropDownItems) option.Checked = option == item;
            };
            languageMenu.DropDownItems.Add(item);
        }
        _menu.Items.Add(languageMenu);
        _menu.Items.Add(new Forms.ToolStripMenuItem("Teach Hearly my voice", null, (_, _) => Dispatcher.Invoke(TeachWakeVoice))
            { ToolTipText = "Say \u201cHey Hearly\u201d 12 times so the wake word learns your voice. Stays on this PC." });
        AddQuestionSpeechOption();
        _menu.Items.Add("Delete local transcripts…", null, (_, _) =>
        {
            if (System.Windows.MessageBox.Show("Delete all saved Hearly transcripts?", "Hearly",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { _transcriptStore.DeleteAll(); }
            catch (Exception) { _panel?.SetSessionStatus("Cleanup failed", "Could not delete the transcript files.", error: true); }
        });
        _menu.Items.Add("Settings", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        _menu.Items.Add("Capture history", null, (_, _) => Dispatcher.Invoke(OpenCaptureHistory));
        AddVisualUploadsOption();
        _menu.Items.Add("Which apps Hearly should hear", null, (_, _) => Dispatcher.Invoke(OpenCaptureAppSettings));
        AddPlaybackTrayItems();
        _soundsItem = new Forms.ToolStripMenuItem("Interface sounds", null, (_, _) => Dispatcher.Invoke(ToggleSounds)) { Checked = _settings.PlaySounds };
        _menu.Items.Add(_soundsItem);
        _clickSoundsItem = new Forms.ToolStripMenuItem("Click sounds", null, (_, _) => Dispatcher.Invoke(ToggleClickSounds)) { Checked = _settings.PlayClickSounds };
        _menu.Items.Add(_clickSoundsItem);
        _menu.Items.Add("Collapse panel", null, (_, _) => Dispatcher.Invoke(() => DismissQuestion()));
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _sessionAction = new Forms.ToolStripMenuItem("Start session", null, (_, _) => Dispatcher.Invoke(AdvanceSession));
        _stopSession = new Forms.ToolStripMenuItem("Stop session", null, (_, _) => Dispatcher.Invoke(StopBackgroundSession));
        _menu.Items.Add(_sessionAction);
        _menu.Items.Add(_stopSession);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _autoStartItem = new Forms.ToolStripMenuItem("Start with Windows", null, (_, _) => Dispatcher.Invoke(ToggleAutoStart)) { Checked = _settings.StartWithWindows };
        _menu.Items.Add(_autoStartItem);
        _menu.Items.Add(new Forms.ToolStripMenuItem("Quit Hearly", null, (_, _) => Dispatcher.Invoke(() => QuitHearly(keepHotkey: true)))
            { ToolTipText = "Closes Hearly. Alt + X still brings it back." });
        _menu.Items.Add(new Forms.ToolStripMenuItem("Quit completely", null, (_, _) => Dispatcher.Invoke(() => QuitHearly(keepHotkey: false)))
            { ToolTipText = "Closes Hearly and stops Alt + X until you start Hearly again." });
        _tray = new Forms.NotifyIcon
        {
            Icon = _trayIcons.Get(false, false, false, false),
            Text = "Hearly",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                Dispatcher.Invoke(TogglePanel);
        };
        _session.StateChanged += UpdateSessionMenu;
        UpdateSessionMenu(_session.State);

        // The capsule stays hidden at startup; saying "Hearly" (or any interaction) shows it.
        _panel.PlaceAtTopCenter();
        if (!_captureTestProfile || (ReleaseAcceptanceUi &&
            Environment.GetEnvironmentVariable("HEARLY_TEST_ENABLE_HOTKEY") == "1")) InitializePushToTalk();
        _visibility = new CapsuleVisibilityController(_panel, IsInteracting);
        _visibility.Start();
        if (!_captureTestProfile)
        {
            StartWakeWord();
            AutoStart.Apply(_settings.StartWithWindows);
        }
        StartCaptureOnboarding();
        if (e.Args.Contains(HotkeyStub.AskArgument))
        {
            // Started by Alt+X from the stub: show Hearly with the ask box, as a tap of Alt+X would.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var target = ScreenWindowTarget.FromStartupArguments(e.Args);
                _questionContext = target is null ? null :
                    new QuestionContext(target.Handle, target.Owner.ProcessId, target.App.DisplayName, "", DateTimeOffset.UtcNow)
                    { ScreenTarget = target };
                _visibility?.Wake();
                ShowTypedQuestion();
                _visibility?.Refresh();
            });
        }
    }

    private void StartWakeWord()
    {
        var listener = new WakeWordListener();
        listener.Detected += command => Dispatcher.BeginInvoke(DispatcherPriority.Send, () => OnWakeCommand(command));
        listener.Heard += WakeLog.Write;
        if (UserVoiceTranscriber.RuntimeInstalled)
        {
            // Second check for short utterances SAPI did not take as "Hearly" (accents it cannot parse).
            listener.SecondOpinion = _userSpeech.TryTranscribeWakeAsync;
            listener.Likely += () => Dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
            {
                if (!_quitRequested && _capture is null) _visibility?.ShowTentatively();
            });
            listener.Unconfirmed += () => Dispatcher.BeginInvoke(() => _visibility?.Retract());
            _ = _userSpeech.WarmUpAsync();
        }
        try
        {
            listener.Start();
            _wakeWord = listener;
        }
        catch (Exception ex)
        {
            // Without wake word detection the capsule could never be summoned by voice; keep it on screen.
            listener.Dispose();
            _visibility?.KeepVisible();
            _panel?.SetSessionStatus("Wake word unavailable", ex.Message, error: true);
        }
    }

    private void OnWakeCommand(WakeCommand command)
    {
        // Ignore the wake phrase while the user is already speaking a question.
        if (_quitRequested || _panel is null || _capture is not null) return;
        if (command == WakeCommand.Listen)
            _questionContext = QuestionContext.Capture(_questionContext);
        _visibility?.Wake();
        if (command != WakeCommand.Listen) return;
        // What was said from just before "Hey Hearly" until now, so "Hey Hearly, what's this" loses no words.
        _wakePreRoll = _wakeWord?.TakePreRoll();
        _tapTimer?.Stop();
        _holdTimer?.Stop();
        ApplyGesture(_gesture.StartContinuous());
    }

    // Anything the user is doing with Hearly right now keeps the capsule visible.
    private bool IsInteracting() =>
        _capture is not null || _transcriptionRequest is not null ||
        _demo.State is DemoQuestionFlow.Phase.Processing or DemoQuestionFlow.Phase.Responding ||
        _panel is { IsExpanded: true } or { IsMouseOver: true } or { SettingsPageOpen: true };

    private void InitializePushToTalk()
    {
        if (_panel is null) return;
        var handle = new WindowInteropHelper(_panel).EnsureHandle();
        var source = HwndSource.FromHwnd(handle);
        if (source is null)
        {
            _panel.SetHotkeyUnavailable("Window message source unavailable.");
            return;
        }
        _pushToTalk = new GlobalPushToTalk(source);
        _pushToTalk.HeldChanged += OnPushToTalkChanged;
        _pushToTalk.ScreenRequested += OnScreenShortcut;
        _pushToTalk.Tapped += OnQuickTap;
        _pushToTalk.CancelRequested += CancelQuestion;
        _hotkeyRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _hotkeyRetryTimer.Tick += (_, _) => TryRegisterPushToTalk();
        TryRegisterPushToTalk();
    }

    private void TryRegisterPushToTalk()
    {
        if (_pushToTalk is null || _panel is null) return;
        if (!_pushToTalk.Register())
        {
            _panel.SetHotkeyUnavailable(_pushToTalk.RegistrationError ?? "Registration failed.");
            _trayQuestionError = true; RefreshTrayAppearance();
            _hotkeyRetryTimer?.Start();
        }
        else
        {
            _hotkeyRetryTimer?.Stop();
            _panel.SetQuestionStatus(QuestionUiState.Ready, "Tap to type | Hold to speak | Double tap for hands-free");
            _trayQuestionError = false; RefreshTrayAppearance();
        }
    }

    private void OnPushToTalkChanged(bool held)
    {
        if (_panel is null) return;
        if (held)
        {
            if (!_gesture.IsContinuous)
                _questionContext = QuestionContext.Capture(_questionContext);
            _visibility?.Wake();
            _tapTimer?.Stop();
            ApplyGesture(_gesture.Press());
            _holdTimer?.Start();
        }
        else
        {
            _holdTimer?.Stop();
            ApplyGesture(_gesture.Release());
        }
    }

    private void OnScreenShortcut()
    {
        var context = QuestionContext.Capture();
        _tapTimer?.Stop();
        _holdTimer?.Stop();
        _gesture.Reset();
        StopVoiceCapture();
        CancelTranscription();
        _visibility?.Wake();
        BeginScreenQuestion("Explain this screen", true, SnapshotQuestion(context));
    }

    private void OnQuickTap()
    {
        OnPushToTalkChanged(true);
        OnPushToTalkChanged(false);
    }

    private void ApplyGesture(QuestionGestureController.Action action)
    {
        switch (action)
        {
            case QuestionGestureController.Action.WaitForTap: _tapTimer?.Start(); break;
            case QuestionGestureController.Action.OpenText: ShowTypedQuestion(); break;
            case QuestionGestureController.Action.StartHold:
            case QuestionGestureController.Action.StartContinuous:
                _demo.Cancel();
                StartQuestion();
                break;
            case QuestionGestureController.Action.FinishVoice: FinishQuestion(); break;
        }
        _visibility?.Refresh();
    }

    private void OpenTypedQuestion()
    {
        _questionContext = QuestionContext.Capture(_questionContext);
        ShowTypedQuestion();
    }

    private void ShowTypedQuestion()
    {
        CancelScreenQuestion();
        CancelTranscription();
        _pushToTalk?.SetCancelEnabled(false);
        _demo.Cancel();
        _panel?.SetQuestionStatus(QuestionUiState.Typing, "Type your question, or hold Alt + X to speak.");
        _panel?.OpenQuestionComposer(_questionContext);
    }

    internal void SubmitTypedQuestion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var input = SnapshotQuestion(_questionContext);
        StopVoiceCapture();
        _gesture.Reset();
        RouteQuestion(text, input);
    }

    private void RouteQuestion(string question, QuestionInput input)
    {
        BeginScreenQuestion(question, IsExplicitScreenQuestion(question), input);
    }

    private void StartQuestion()
    {
        CancelTranscription();
        if (_capture is not null) return;
        var capture = new MicrophoneCapture();
        var preRoll = _wakePreRoll ?? [];
        _wakePreRoll = null;
        try
        {
            capture.Start(preRoll);
            Array.Clear(preRoll);
            _panel?.OpenQuestionComposer(_questionContext, focus: false);
            _panel?.SetVoiceMode(true);
            _panel?.SetVoiceCaptureActive(true, _gesture.IsContinuous);
            _capture = capture;
            _pushToTalk?.SetCancelEnabled(true);
            _questionClock.Restart();
            _recordingTimer?.Start();
            _panel?.SetQuestionStatus(QuestionUiState.Listening, _gesture.IsContinuous ? "Hands-free: press Alt + X or Stop to submit." : "Release Alt + X to submit.");
            _trayListening = true; _trayQuestionError = false; RefreshTrayAppearance();
        }
        catch (Exception ex)
        {
            capture.Dispose();
            _capture = null; _pushToTalk?.SetCancelEnabled(false); _recordingTimer?.Stop();
            _gesture.Reset();
            _panel?.OpenQuestionComposer(_questionContext, focus: false);
            _panel?.SetVoiceCaptureActive(false);
            _panel?.SetVoiceMode(false);
            _panel?.SetQuestionStatus(QuestionUiState.Error, $"Microphone: {ex.Message}");
            _trayListening = false; _trayQuestionError = true; RefreshTrayAppearance();
        }
    }

    private void PollMicrophone(object? sender, EventArgs e)
    {
        if (_capture is null) return;
        try
        {
            _capture.Drain();
            _panel?.SetMicLevel(_capture.Level.VisualPeak);
            if (_capture.IsFull || _questionClock.Elapsed.TotalSeconds >= QuestionAudioBuffer.MaximumSeconds)
            {
                _gesture.Reset(); FinishQuestion(reachedLimit: true);
                return;
            }
            _panel?.SetQuestionStatus(QuestionUiState.Listening, $"{(_gesture.IsContinuous ? "Hands-free" : "Hold to speak")} | {_capture.DurationSeconds:F1}s | {(_gesture.IsContinuous ? "Alt + X to stop" : "Release to send")}");
        }
        catch (Exception ex)
        {
            _gesture.Reset(); StopVoiceCapture();
            _panel?.SetQuestionStatus(QuestionUiState.Error, $"Microphone: {ex.Message}");
            _trayListening = false; _trayQuestionError = true; RefreshTrayAppearance();
        }
    }

    private void FinishQuestion(bool reachedLimit = false)
    {
        _pushToTalk?.SetCancelEnabled(false);
        _recordingTimer?.Stop();
        _questionClock.Stop();
        _trayListening = false; RefreshTrayAppearance();
        var capture = _capture;
        _capture = null;
        _panel?.SetVoiceCaptureActive(false);
        if (capture is null) return;
        var input = SnapshotQuestion(_questionContext);

        byte[]? pcm = null;
        try
        {
            pcm = capture.Stop();
            _panel?.SetVoiceMode(false);
        }
        catch (Exception ex)
        {
            _panel?.SetVoiceMode(false);
            ShowTranscriptionError($"Microphone: {ex.Message}");
        }
        finally { capture.Dispose(); }

        if (pcm is null) return;
        if (pcm.Length == 0)
        {
            ShowTranscriptionError("No audio captured. Try again.");
            return;
        }

        // The asynchronous submission owns this PCM array and clears it in every exit path.
        _ = TranscribeQuestionAsync(pcm, reachedLimit, input);
    }

    private void CancelTranscription()
    {
        CancelScreenQuestion();
        var request = _transcriptionRequest;
        _transcriptionRequest = null;
        request?.Cancel();
    }

    private void ShowTranscriptionError(string message)
    {
        _panel?.OpenQuestionComposer(_questionContext, focus: false);
        _panel?.SetQuestionStatus(QuestionUiState.Error, message);
        _trayQuestionError = true;
        RefreshTrayAppearance();
    }

    private async Task TranscribeQuestionAsync(byte[] pcm, bool reachedLimit, QuestionInput input)
    {
        CancelTranscription();
        using var request = new System.Threading.CancellationTokenSource();
        _transcriptionRequest = request;
        bool IsCurrent() => ReferenceEquals(_transcriptionRequest, request) && !request.IsCancellationRequested;
        try
        {
            _trayQuestionError = false;
            RefreshTrayAppearance();
            _panel?.OpenQuestionComposer(_questionContext, focus: false);
            var (cloud, speechProviderName) = GetCloudQuestionProvider(pcm.Length);
            _panel?.SetQuestionStatus(QuestionUiState.Transcribing, cloud is null
                ? "Transcribing locally. Esc to cancel." : $"Transcribing with {speechProviderName}. Esc to cancel.");
            _pushToTalk?.SetCancelEnabled(true);
            // A wake phrase the recording caught at its start ("Hey Hearly, listen…") is not part of the question.
            var transcript = WakePhrases.StripLeadingWake(
                await QuestionSpeechOperation.RunAsync(cloud ?? _userSpeech, pcm, request.Token,
                    cloud is null ? null : _userSpeech, () => Dispatcher.BeginInvoke(() =>
                    {
                        if (IsCurrent()) _panel?.SetQuestionStatus(QuestionUiState.Transcribing,
                            $"{speechProviderName} unavailable. Transcribing locally.");
                    })));
            if (!IsCurrent()) return;
            if (string.IsNullOrWhiteSpace(transcript))
                throw new TranscriptionException("Only the wake phrase was heard. Ask your question after \"Hey Hearly, listen\".");
            RouteQuestion(transcript, input);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (TranscriptionException ex)
        {
            if (IsCurrent()) ShowTranscriptionError(ex.Message);
        }
        catch (Exception)
        {
            if (IsCurrent()) ShowTranscriptionError("Could not transcribe your question. Please try again.");
        }
        finally
        {
            Array.Clear(pcm);
            if (ReferenceEquals(_transcriptionRequest, request))
            {
                _transcriptionRequest = null;
                if (_demo.State != DemoQuestionFlow.Phase.Processing && _screenQuestion is null)
                    _pushToTalk?.SetCancelEnabled(false);
            }
        }
    }

    private void StopVoiceCapture()
    {
        CancelTranscription();
        _holdTimer?.Stop();
        _tapTimer?.Stop();
        _pushToTalk?.SetCancelEnabled(false);
        _recordingTimer?.Stop();
        _questionClock.Stop();
        _trayListening = false; RefreshTrayAppearance();
        _capture?.Dispose();
        _capture = null;
        _panel?.SetVoiceCaptureActive(false);
        _panel?.SetVoiceMode(false);
    }

    private void DismissQuestion()
    {
        CancelScreenQuestion();
        _gesture.Reset();
        StopVoiceCapture();
        _demo.Cancel();
        _panel?.SetExpanded(false);
        _panel?.SetQuestionStatus(QuestionUiState.Ready, "Tap to type | Hold to speak | Double tap for hands-free");
    }

    private void CancelQuestion()
    {
        DismissQuestion();
        _panel?.SetQuestionStatus(QuestionUiState.Ready, "Tap to type | Hold to speak | Double tap for hands-free");
    }
    private async void AdvanceSession()
    {
        if (_sessionBusy) return;
        _autoCapturePaused = !_autoCapturePaused;
        if (_autoCapturePaused)
        {
            InterruptAutomaticCapture();
            await PauseAutomaticCaptureAsync();
        }
        else { _failedCaptureSources.Clear(); _speechIdleSources.Clear(); PollAudioSources(null, EventArgs.Empty); }
        UpdateSessionMenu(_session.State);
        _panel?.SetAutomaticCapturePaused(_autoCapturePaused);
    }

    private async void PollAudioSources(object? sender, EventArgs e)
    {
        if (_sourceScanRunning || _quitRequested || _panel is null) return;
        _sourceScanRunning = true;
        try
        {
            if (_captureInventoryReady && DateTimeOffset.UtcNow >= _nextCaptureInventory)
                _ = RefreshCaptureInventoryAsync();
            var (sources, endpoints) = await Task.Run(ScanPlaybackApps);
            if (!_quitRequested)
            {
                if (_renderEndpoints is not null && !_renderEndpoints.SetEquals(endpoints))
                    InterruptAutomaticCapture();
                _renderEndpoints = endpoints;
                ObserveAudioApps(sources);
                await SyncDetectedSourcesAsync(sources);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException)
        {
            if (!_quitRequested && _session.State == SessionState.Idle)
                _panel?.SetSessionStatus("Detection unavailable", ex.Message, error: true);
        }
        finally { _sourceScanRunning = false; }
    }

    private async void PurgeExpiredTranscripts(object? sender, EventArgs e)
    {
        if (_transcriptCleanupRunning || _quitRequested) return;
        _transcriptCleanupRunning = true;
        try
        {
            await Task.Run(() =>
            {
                _transcriptStore.PurgeExpired();
                _screenTextIndex?.PurgeExpired();
            });
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            // Do not claim that expired data was deleted if the filesystem is unavailable.
            _panel?.SetSessionStatus("Transcript cleanup unavailable", "Local transcript expiry will retry.", error: true);
        }
        finally { _transcriptCleanupRunning = false; }
    }

    private async Task SyncDetectedSourcesAsync(IReadOnlyList<ResolvedPlaybackSource> resolved)
    {
        if (_sessionBusy) return;
        SetSessionBusy(true);
        try
        {
            var sources = resolved.Select(source => source.Detected).ToArray();
            var active = sources.Select(s => (s.Source.ProcessId, s.Source.StartedUtc)).ToHashSet();
            _failedCaptureSources.RemoveWhere(key => !active.Contains(key));
            var now = _playbackClock.Elapsed;
            var (eligible, holdCurrent, currentHasNoVoice, keepTranscribedSource) = SelectablePlayback(resolved, now);
            var selected = _playbackSelector.Select(eligible, QuestionContext.GetForegroundProcessId(), now, holdCurrent, currentHasNoVoice,
                keepTranscribedSource);
            _panel?.ShowDetectedSources(sources, selected);

            var outputRoute = eligible.FirstOrDefault(source => source.Source == selected)?.OutputRoute;
            bool routeChanged = outputRoute is not null && _activeOutputRoute is not null &&
                !string.Equals(outputRoute, _activeOutputRoute, StringComparison.OrdinalIgnoreCase);
            foreach (var key in _backgroundMonitors.Keys.Where(key =>
                routeChanged || selected is null || key != (selected.ProcessId, selected.StartedUtc)).ToArray())
            {
                var monitor = _backgroundMonitors[key];
                StopAutomaticScreenCapture();
                _backgroundMonitors.Remove(key);
                _activeCaptureApp = null;
                _activeOutputRoute = null;
                var stopTranscription = StopLocalTranscriptionAsync();
                try { await monitor.InterruptAsync(); }
                finally { await stopTranscription; }
            }
            if (selected is not null && CanCapture)
            {
                var key = (selected.ProcessId, selected.StartedUtc);
                if (!_backgroundMonitors.ContainsKey(key) && CaptureAppInventory.Resolve(selected) is { } app &&
                    AllowsCapture(app.Id))
                {
                    EnsureLocalTranscription(app.Id);
                    var pipeline = _backgroundTranscription;
                    _backgroundMonitors.Add(key, new SessionAudioMonitor(selected, detectSpeech: true,
                        onChunk: pipeline is null ? null : pipeline.Enqueue));
                    _activeCaptureApp = app;
                    _playbackSpeechHold = new PlaybackSpeechHold(now);
                    _activePlaybackStartedTick = Environment.TickCount64;
                    _speechHoldRemaining = PlaybackSpeechHold.Duration;
                }
            }
            if (_backgroundMonitors.Count > 0)
            {
                _activeOutputRoute = outputRoute ?? _activeOutputRoute;
                if (_session.State == SessionState.Idle) _session.Start();
                else if (_session.State == SessionState.Paused) _session.Resume();
                _backgroundTimer?.Start();
                _trayCaptureError = false;
            }
            else
            {
                _backgroundTimer?.Stop();
                _session.Stop();
                _trayRecording = false;
                bool ambiguous = eligible.Count(s => s.HasSignal) > 1;
                bool captureFailed = _failedCaptureSources.Count > 0 && !ambiguous;
                _trayCaptureError = captureFailed;
                RefreshTrayAppearance();
                if (!CanCapture)
                {
                    _panel?.SetSessionStatus("Automatic capture off",
                        _captureSetupComplete ? "Capture is paused or Windows is locked."
                            : "Review which apps Hearly can hear and finish setup.");
                    return;
                }
                _panel?.SetSessionStatus(captureFailed ? "Capture unavailable" :
                    ambiguous ? "Multiple audio sources" : "Waiting for audio",
                    captureFailed ? "An audio stream ended unexpectedly. Resume automatic capture to retry." :
                    ambiguous ? "Waiting for a clear audio source." : _preferredPlaybackApp is { } preferred
                        ? $"Waiting for {preferred.DisplayName}." : "Waiting for an app to produce sound or resume playback.",
                    error: captureFailed);
            }
        }
        catch (Exception ex) { await FailBackgroundAsync(ex); }
        finally { FinishTransition(); }
    }

    private void EnsureLocalTranscription(string appId)
    {
        if (_backgroundTranscription is not null) return;
        if (!FasterWhisperTranscriber.RuntimeInstalled)
        {
            _backgroundTranscriptionUnavailable = "Local speech runtime missing";
            return;
        }
        _backgroundTranscription = new BackgroundTranscriptPipeline(_localSpeech, _transcriptStore, appId);
        _backgroundTranscriptionUnavailable = null;
    }

    private async Task StopLocalTranscriptionAsync()
    {
        var pipeline = _backgroundTranscription;
        _backgroundTranscription = null;
        if (pipeline is not null) await pipeline.DisposeAsync().ConfigureAwait(false);
    }

    private async void StopBackgroundSession()
    {
        _autoCapturePaused = true;
        InterruptAutomaticCapture();
        if (_sessionBusy) { _pauseRequested = true; return; }
        await PauseAutomaticCaptureAsync();
        UpdateSessionMenu(_session.State);
        _panel?.SetAutomaticCapturePaused(true);
    }

    private async Task PauseAutomaticCaptureAsync()
    {
        if (_sessionBusy) return;
        SetSessionBusy(true);
        try
        {
            await StopMonitorAsync();
            _session.Stop();
            _panel?.SetSessionStatus("Capture paused", "Resume automatic capture whenever you are ready.");
        }
        finally { FinishTransition(); }
    }

    private async Task StopMonitorAsync()
    {
        StopAutomaticScreenCapture();
        _playbackSelector.Reset();
        _panel?.ClearSelectedSource();
        _backgroundTimer?.Stop();
        var monitors = _backgroundMonitors.Values.ToArray();
        _backgroundMonitors.Clear();
        _activeCaptureApp = null;
        _activeOutputRoute = null;
        var stopTranscription = StopLocalTranscriptionAsync();
        try
        {
            foreach (var monitor in monitors) await monitor.InterruptAsync().ConfigureAwait(false);
        }
        finally
        {
            await stopTranscription.ConfigureAwait(false);
            if (Dispatcher.CheckAccess()) { _trayRecording = false; RefreshTrayAppearance(); }
            else _ = Dispatcher.BeginInvoke(() => { _trayRecording = false; RefreshTrayAppearance(); });
        }
    }

    private async Task FailBackgroundAsync(Exception ex)
    {
        try { await StopMonitorAsync(); } catch { /* Original failure is reported below. */ }
        _session.Stop();
        _panel?.SetSessionStatus("Capture error", ex.GetBaseException().Message, error: true);
        _trayCaptureError = true; RefreshTrayAppearance();
    }

    private async void PollBackgroundAudio(object? sender, EventArgs e)
    {
        if (_sessionBusy || _backgroundMonitors.Count == 0) return;
        var monitors = _backgroundMonitors.Values.ToArray();
        if (monitors.Any(m => m.Completion.IsCompleted))
        {
            SetSessionBusy(true);
            try
            {
                bool faulted = false;
                foreach (var ended in _backgroundMonitors.Where(p => p.Value.Completion.IsCompleted).ToArray())
                {
                    StopAutomaticScreenCapture();
                    _backgroundMonitors.Remove(ended.Key);
                    _activeCaptureApp = null;
                    _activeOutputRoute = null;
                    var stopTranscription = StopLocalTranscriptionAsync();
                    try { await ended.Value.StopAsync(); }
                    catch
                    {
                        _failedCaptureSources.Add(ended.Key);
                        faulted = true;
                    }
                    finally { await stopTranscription; }
                }
                if (_backgroundMonitors.Count == 0)
                {
                    _session.Stop();
                    _backgroundTimer?.Stop();
                    _trayRecording = false;
                    _trayCaptureError = faulted;
                    RefreshTrayAppearance();
                    _panel?.SetSessionStatus(faulted ? "Capture unavailable" : "Waiting for audio",
                        faulted ? "An audio stream ended unexpectedly. Restart its app or resume automatic capture to retry."
                                : "Waiting for an app to produce sound.", error: faulted);
                    return;
                }
            }
            finally { FinishTransition(); }
        }
        var snapshots = _backgroundMonitors.Values.Select(m => (m.Source, Sample: m.ReadSnapshot())).ToArray();
        int started = snapshots.Count(s => s.Sample.Started);
        if (started > 0)
        {
            var monitor = _backgroundMonitors.Values.First();
            var speech = monitor.ReadSpeechSnapshot();
            UpdateAutomaticScreenCapture(monitor);
            string status = speech is { Ready: true }
                ? speech.Value.InSpeech ? "Speech detected" : $"Waiting for speech ({Math.Ceiling(_speechHoldRemaining.TotalSeconds):0}s hold)"
                : "Starting speech detection";
            string detail = $"Audio: {_activeCaptureApp?.DisplayName ?? snapshots[0].Source.Label} | Auto screenshots: {AutomaticScreenshotLabel}";
            if (speech is { ProducedChunks: > 0 })
                detail += $" | {speech.Value.ProducedChunks} speech chunks";
            if (speech is { DroppedPackets: > 0 })
                detail += $" | {speech.Value.DroppedPackets} audio packets skipped";
            if (_backgroundTranscription is { } transcription)
            {
                detail += $" | {transcription.Saved} transcripts";
                if (transcription.Failed > 0 || transcription.Dropped > 0)
                    detail += $" | STT failed: {transcription.Failed}, skipped: {transcription.Dropped}";
                if (transcription.LastFailure is { } reason) detail += $" | {reason}";
            }
            else if (_backgroundTranscriptionUnavailable is not null)
                detail += $" | {_backgroundTranscriptionUnavailable}";
            _panel?.SetSessionStatus(status, detail, recording: true);
            _trayRecording = true; RefreshTrayAppearance();
        }
    }

    private void SetSessionBusy(bool busy)
    {
        _sessionBusy = busy;
        _panel?.SetSessionBusy(busy);
        if (_sessionAction is not null) _sessionAction.Enabled = !busy;
        if (_stopSession is not null) _stopSession.Enabled = !busy && !_autoCapturePaused;
    }

    private void FinishTransition()
    {
        SetSessionBusy(false);
        if (_pauseRequested && !_quitRequested)
        {
            _pauseRequested = false;
            StopBackgroundSession();
        }
        if (_quitRequested) QuitHearly();
    }

    private void UpdateSessionMenu(SessionState state)
    {
        if (_sessionAction is not null)
            _sessionAction.Text = _autoCapturePaused ? "Resume automatic capture" : "Pause automatic capture";
        if (_stopSession is not null) _stopSession.Enabled = !_sessionBusy && !_autoCapturePaused;
        RefreshTrayAppearance();
    }

    private void RefreshTrayAppearance()
    {
        if (_tray is null) return;
        if (_trayAudioSource is not null)
            _trayAudioSource.Text = "Audio: " + (_activeCaptureApp?.DisplayName ?? "off");
        if (_trayScreenSource is not null)
            _trayScreenSource.Text = "Auto screenshots: " + AutomaticScreenshotLabel;
        var error = _trayCaptureError || _trayQuestionError;
        _tray.Icon = _trayIcons.Get(_trayRecording, _trayListening, error, _session.State == SessionState.Paused);
        var active = _activeCaptureApp?.DisplayName ?? "approved app";
        if (active.Length > 45) active = active[..45];
        _tray.Text = _trayRecording ? $"Hearly - listening to {active}"
            : _trayListening ? "Hearly - listening"
            : _trayCaptureError ? "Hearly - capture error; audio off"
            : _session.State == SessionState.Paused ? "Hearly - paused"
            : _session.State == SessionState.Active ? "Hearly - opening selected audio source"
            : _trayQuestionError ? "Hearly - question shortcut or microphone unavailable"
            : "Hearly - ready (Alt+X to ask)";
    }

    // Opens the full settings (Hearly.SettingsUi's SettingsView, sidebar and pages) inside the capsule's own
    // morphing surface, so it grows out of Hearly like every other page instead of opening a separate window.
    // The capsule's Settings button and the tray menu both land here. HearlySettings stays the only persistence.
    private void OpenSettings()
    {
        if (_panel is null) return;
        if (_panel.SettingsPageContent is SettingsView) { _panel.Activate(); return; }
        DismissQuestion();
        _visibility?.Wake();
        var current = new HearlyPreferences(_settings.ExpandOnHover, _settings.OpenPanelOnLaunch, _settings.EnableAnimations, _settings.PlaySounds, _settings.StartWithWindows, _settings.AllowVisualUploads, _settings.PlayClickSounds);
        var view = new SettingsView(current);
        view.CaptureAppsRequested += (_, _) => OpenCaptureAppSettings();
        AttachAppsPage(view);
        if (view.FindName("Panel") is System.Windows.Controls.Border shell)
        {
            // The capsule surface already draws the dark rounded shape; the view only supplies its content.
            shell.Background = System.Windows.Media.Brushes.Transparent;
            shell.BorderThickness = new Thickness(0);
        }
        if (_settingsError is not null) view.ShowNotice(_settingsError, isError: true);
        view.Saved += (_, e) =>
        {
            var next = new HearlySettings
            {
                ExpandOnHover = e.Preferences.ExpandOnHover,
                OpenPanelOnLaunch = e.Preferences.OpenPanelOnLaunch,
                EnableAnimations = e.Preferences.EnableAnimations,
                PlaySounds = e.Preferences.PlaySounds,
                PlayClickSounds = e.Preferences.PlayClickSounds,
                StartWithWindows = e.Preferences.StartWithWindows,
                UseGroqQuestionSpeech = _settings.UseGroqQuestionSpeech,
                UseGnaniQuestionSpeech = _settings.UseGnaniQuestionSpeech,
                AllowVisualUploads = e.Preferences.AllowVisualUploads
            };
            if (!next.Save(SettingsPath, out _settingsError))
            {
                e.Reject(_settingsError ?? "Settings could not be saved. Try again.");
                return;
            }
            _settings = next;
            _panel?.ApplyPreferences(next);
            if (_soundsItem is not null) _soundsItem.Checked = next.PlaySounds;
            if (_clickSoundsItem is not null) _clickSoundsItem.Checked = next.PlayClickSounds;
            if (!_captureTestProfile) AutoStart.Apply(next.StartWithWindows);
            if (_autoStartItem is not null) _autoStartItem.Checked = next.StartWithWindows;
            Dispatcher.BeginInvoke(() => _panel?.HideSettingsPage());
        };
        view.Canceled += (_, _) => _panel?.HideSettingsPage();
        _panel.ShowSettingsPage(view);
    }

    private Forms.ToolStripMenuItem? _soundsItem, _clickSoundsItem, _autoStartItem;
    private bool _isHotkeyStub, _quitKeepsHotkey;

    private void ToggleAutoStart()
    {
        var next = new HearlySettings
        {
            ExpandOnHover = _settings.ExpandOnHover,
            OpenPanelOnLaunch = _settings.OpenPanelOnLaunch,
            EnableAnimations = _settings.EnableAnimations,
            PlaySounds = _settings.PlaySounds,
            PlayClickSounds = _settings.PlayClickSounds,
            StartWithWindows = !_settings.StartWithWindows,
            UseGroqQuestionSpeech = _settings.UseGroqQuestionSpeech,
            UseGnaniQuestionSpeech = _settings.UseGnaniQuestionSpeech,
            AllowVisualUploads = _settings.AllowVisualUploads
        };
        if (!next.Save(SettingsPath, out _settingsError)) return;
        _settings = next;
        if (!_captureTestProfile) AutoStart.Apply(next.StartWithWindows);
        if (_autoStartItem is not null) _autoStartItem.Checked = next.StartWithWindows;
    }

    private void ToggleClickSounds()
    {
        var next = new HearlySettings
        {
            ExpandOnHover = _settings.ExpandOnHover,
            OpenPanelOnLaunch = _settings.OpenPanelOnLaunch,
            EnableAnimations = _settings.EnableAnimations,
            PlaySounds = _settings.PlaySounds,
            PlayClickSounds = !_settings.PlayClickSounds,
            StartWithWindows = _settings.StartWithWindows,
            UseGroqQuestionSpeech = _settings.UseGroqQuestionSpeech,
            UseGnaniQuestionSpeech = _settings.UseGnaniQuestionSpeech,
            AllowVisualUploads = _settings.AllowVisualUploads
        };
        if (!next.Save(SettingsPath, out _settingsError)) return;
        _settings = next;
        _panel?.ApplyPreferences(next);
        if (_clickSoundsItem is not null) _clickSoundsItem.Checked = next.PlayClickSounds;
    }

    private void ToggleSounds()
    {
        var next = new HearlySettings
        {
            ExpandOnHover = _settings.ExpandOnHover,
            OpenPanelOnLaunch = _settings.OpenPanelOnLaunch,
            EnableAnimations = _settings.EnableAnimations,
            PlaySounds = !_settings.PlaySounds,
            PlayClickSounds = _settings.PlayClickSounds,
            StartWithWindows = _settings.StartWithWindows,
            UseGroqQuestionSpeech = _settings.UseGroqQuestionSpeech,
            UseGnaniQuestionSpeech = _settings.UseGnaniQuestionSpeech,
            AllowVisualUploads = _settings.AllowVisualUploads
        };
        if (!next.Save(SettingsPath, out _settingsError)) return;
        _settings = next;
        _panel?.ApplyPreferences(next);
        if (_soundsItem is not null) _soundsItem.Checked = next.PlaySounds;
    }

    private void SaveSettings(HearlySettings value)
    {
        value.UseGroqQuestionSpeech = _settings.UseGroqQuestionSpeech;
        value.UseGnaniQuestionSpeech = _settings.UseGnaniQuestionSpeech;
        value.AllowVisualUploads = _settings.AllowVisualUploads;
        if (!value.Save(SettingsPath, out _settingsError))
        {
            _panel?.SetSettingsFeedback(_settingsError ?? "Unable to save.");
            return;
        }
        _settings = value;
        _panel?.ApplyPreferences(value);
        _panel?.SetSettingsFeedback("Preferences saved locally.");
    }

    private void ShowPanel()
    {
        if (_panel is null) return;
        _visibility?.Wake();
        _panel.SetExpanded(true);
        _panel.Activate();
    }

    private void TogglePanel()
    {
        if (_panel is null) return;
        if (_panel.IsExpanded) DismissQuestion();
        else ShowPanel();
    }

    private void QuitHearly() => QuitHearly(_quitKeepsHotkey);

    private async void QuitHearly(bool keepHotkey)
    {
        _quitKeepsHotkey = keepHotkey;
        _quitRequested = true;
        InterruptAutomaticCapture();
        if (_sessionBusy) return;
        SetSessionBusy(true);
        try { await StopMonitorAsync(); } catch { }
        try { await StopLocalTranscriptionAsync(); } catch { }
        _session.Stop();
        StopQuestionServices();
        _panel?.AllowClose();
        Shutdown();
        if (keepHotkey && !_captureTestProfile) HotkeyStub.Launch();
    }

    private void StopQuestionServices()
    {
        _hotkeyRetryTimer?.Stop();
        if (_pushToTalk is not null)
        {
            _pushToTalk.HeldChanged -= OnPushToTalkChanged;
            _pushToTalk.ScreenRequested -= OnScreenShortcut;
            _pushToTalk.Tapped -= OnQuickTap;
            _pushToTalk.CancelRequested -= CancelQuestion;
            _pushToTalk.Dispose();
            _pushToTalk = null;
        }
        CancelQuestion();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_isHotkeyStub) { base.OnExit(e); return; }
        _answerNarrator.Dispose();
        _quitRequested = true;
        DisposeCapturePolicy();
        DisposeScreenHistory();
        _visibility?.Stop();
        _wakeWord?.Dispose();
        _wakeWord = null;
        _sourceDiscoveryTimer?.Stop();
        _transcriptExpiryTimer?.Stop();
        _showPanelSignal?.Dispose();
        _session.StateChanged -= UpdateSessionMenu;
        _backgroundTimer?.Stop();
        try { StopMonitorAsync().GetAwaiter().GetResult(); } catch { }
        try { StopLocalTranscriptionAsync().GetAwaiter().GetResult(); } catch { }
        StopQuestionServices();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _localSpeech.Dispose();
        _userSpeech.Dispose();
        _menu?.Dispose();
        _trayIcons.Dispose();
        if (_ownsInstance) _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}










