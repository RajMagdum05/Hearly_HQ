using System.Windows;
using System.Windows.Controls;
using Hearly.App;
using Hearly.Companion;
using Hearly.Listen;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args is ["--current-question-checks", var lectureFixture])
        {
            CurrentQuestionChecks.RunAsync(lectureFixture).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--retrieval-handoff"])
        {
            RetrievalWindowChecks.Run();
            return;
        }
        if (args is ["--capture-history-checks"])
        {
            try { CaptureHistoryViewChecks.Run(); }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            return;
        }
        if (args is ["--capture-acceptance", "--live-audio-handoff", var handoffA, var handoffB, var handoffAudio, var handoffAction])
        {
            try { LiveAudioHandoffChecks.Run(handoffA, handoffB, handoffAudio, handoffAction); }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            return;
        }
        if (args is ["--capture-acceptance", "--live-app-switch", var switchPlayer, var switchAudio, var phase])
        {
            try { LiveAppSwitchChecks.Run(switchPlayer, switchAudio, phase == "restart"); }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            return;
        }
        if (args is ["--capture-acceptance", "--release-screen-checks", var chrome, var audioPath, var fixture, var keyFile])
        {
            ReleaseScreenChecks.Run(chrome, audioPath, fixture, keyFile);
            return;
        }
        if (args is ["--screen-model-checks"])
        {
            ScreenQuestionModelChecks.RunAsync(false, null).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--screen-model-live", var credentials])
        {
            ScreenQuestionModelChecks.RunAsync(true, credentials).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--screen-expiry-checks", var evidenceDirectory])
        {
            ScreenWindowChecks.RunExpiryChecks(evidenceDirectory);
            return;
        }
        if (args is ["--screen-change-checks", var changeSignal])
        {
            ScreenWindowChecks.RunChangeChecks(changeSignal);
            return;
        }
        if (args is ["--screen-frame-checks"])
        {
            ScreenWindowChecks.RunFrameChecks();
            return;
        }
        if (args is ["--screen-editor-checks"])
        {
            ScreenWindowChecks.RunEditorChecks();
            return;
        }
        if (args is ["--screen-editor-fixture", var editorTitle, var protection])
        {
            ScreenWindowChecks.RunEditorFixture(editorTitle, bool.Parse(protection));
            return;
        }
        if (args is ["--screen-target-checks", var browser, var targetDirectory])
        {
            ScreenWindowChecks.Run(browser, targetDirectory);
            return;
        }
        if (args is ["--capture-acceptance", "--restart", var previouslyAllowed, var playbackAudio])
        {
            CaptureDesktopChecks.VerifyRestart(previouslyAllowed, playbackAudio);
            return;
        }
        if (args is ["--capture-acceptance", var player, var competitor, var audio])
        {
            CaptureDesktopChecks.Run("", player, competitor, audio);
            return;
        }
        if (args is ["--capture-acceptance", var script, var shell])
        {
            CaptureDesktopChecks.Run(script, shell);
            return;
        }
        if (args is ["--capture-inventory"])
        {
            foreach (var entry in CaptureAppInventory.ScanInstalled())
                Console.WriteLine($"{(entry.EnabledByDefault ? "default" : "off")} | {entry.App.DisplayName} | {entry.App.Id}");
            return;
        }
        if (args is ["--lecture", var pid] && int.TryParse(pid, out int expectedProcess))
        {
            RoutedSttChecks.RunAsync([], false, expectedProcess).GetAwaiter().GetResult();
            return;
        }
        if (args is ["--routed-stt-native" or "--routed-stt-soak", .. var fixtures])
        {
            RoutedSttChecks.RunAsync(fixtures, args[0] == "--routed-stt-soak").GetAwaiter().GetResult();
            return;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        QuestionSpeechChecks.RunAsync().GetAwaiter().GetResult();
        GnaniQuestionChecks.RunAsync().GetAwaiter().GetResult();
        GroqQuestionChecks.RunAsync().GetAwaiter().GetResult();
        BackgroundTranscriptChecks.RunAsync().GetAwaiter().GetResult();
        ApiCredentialChecks.Run();
        CapturePermissionChecks.Run();
        ScreenQuestionChecks.RunAsync().GetAwaiter().GetResult();
        ScreenHistoryChecks.Run();
        var session = new SessionController();
        var window = new MainWindow(session);
        T Find<T>(string name) where T : FrameworkElement => (T)window.FindName(name);
        void Test(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException($"FAIL: {name}");
            Console.WriteLine($"PASS: {name}");
        }

        Test(Enumerable.Range(0, 7).All(i => ClickyMotion.WaveHeight(i, 0, 1, true) == 4), "Clicky-derived waveform stays flat on silence");
        Test(ClickyMotion.WaveHeight(3, 8192, 0, false) > ClickyMotion.WaveHeight(0, 8192, 0, false), "Clicky-derived center profile");
        Test(ClickyMotion.WaveHeight(3, 32768, 0, true) <= 27 && ClickyMotion.WaveHeight(3, 1000, 0, false) < ClickyMotion.WaveHeight(3, 8192, 0, false), "Waveform is bounded and amplitude reactive");
        Test(ClickyMotion.SmoothHeight(4, 27, true) > 4 && ClickyMotion.SmoothHeight(4, 27, true) < 27,
             "Waveform attack is smooth rather than jumping");
        double decay = 27;
        for (int i = 0; i < 14; i++) decay = ClickyMotion.SmoothHeight(decay, 4, true);
        Test(decay == 4, "Waveform returns exactly to rest after sustained silence");
        Test(ClickyMotion.SmoothHeight(4, 22, false) == 22 && ClickyMotion.SmoothHeight(22, 4, false) == 4,
             "Reduced motion shows level directly without interpolating");
        window.SetQuestionStatus(QuestionUiState.Thinking, "Demo");
        Test(Find<System.Windows.Shapes.Path>("ProcessingIndicator").Visibility == Visibility.Visible, "Clicky-derived processing spinner visible");
        window.SetQuestionStatus(QuestionUiState.Ready, "Ready");
        Test(Find<System.Windows.Shapes.Path>("ProcessingIndicator").Visibility == Visibility.Collapsed, "Processing spinner stops outside processing");
        var settingsPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Hearly-settings-test-" + Guid.NewGuid().ToString("N"), "settings.json");
        var defaults = HearlySettings.Load(settingsPath, out var settingsError);
        Test(defaults.ExpandOnHover && defaults.OpenPanelOnLaunch && defaults.EnableAnimations && settingsError is null, "Settings default to visible, interactive dock");
        var prefs = new HearlySettings { ExpandOnHover = false, OpenPanelOnLaunch = false, EnableAnimations = false };
        Test(prefs.Save(settingsPath, out settingsError) && settingsError is null, "Clicky-derived settings persist successfully");
        var restored = HearlySettings.Load(settingsPath, out settingsError);
        Test(!restored.ExpandOnHover && !restored.OpenPanelOnLaunch && !restored.EnableAnimations && settingsError is null, "Preferences survive a reload");
        window.ApplyPreferences(restored);
        window.OpenSettings();
        Test(Find<StackPanel>("SettingsPanel").Visibility == Visibility.Visible && Find<Border>("SessionCard").Visibility == Visibility.Collapsed && Find<CheckBox>("HoverPreference").IsChecked == false, "Settings opens inside Hearly dock with saved preferences");
        window.OpenQuestionComposer(null, focus: false);
        Test(Find<StackPanel>("SettingsPanel").Visibility == Visibility.Collapsed && Find<StackPanel>("QuestionComposer").Visibility == Visibility.Visible, "Question mode closes settings");
        window.SetExpanded(false);
        window.ApplyPreferences(defaults);
        System.IO.File.WriteAllText(settingsPath, "{ invalid");
        Test(HearlySettings.Load(settingsPath, out settingsError).ExpandOnHover && settingsError is not null, "Malformed settings recover with truthful warning");
        System.IO.File.Delete(settingsPath);
        System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(settingsPath)!);
        string signalName = @"Local\Hearly.ShowPanel.Test." + Guid.NewGuid().ToString("N");
        using (var received = new System.Threading.ManualResetEventSlim())
        using (var listener = new ShowPanelSignal(() => received.Set(), signalName))
        {
            Test(ShowPanelSignal.Notify(signalName) && received.Wait(2000), "Clicky-derived second-launch signal reaches running listener");
        }
        var flow = new DemoQuestionFlow();
        Test(flow.State == DemoQuestionFlow.Phase.Idle && flow.LastReply is null, "Demo starts idle");
        flow.Begin("First question");
        Test(flow.State == DemoQuestionFlow.Phase.Processing && flow.CurrentReply is null, "Question enters processing without fabricated response");
        Test(flow.Advance() == DemoQuestionFlow.Phase.Responding && flow.CurrentReply!.StartsWith("Demo response:"), "Demo response is explicitly labeled");
        Test(flow.Advance() == DemoQuestionFlow.Phase.FollowUp, "Response transitions to follow-up");
        var previous = flow.LastReply;
        flow.Begin("First question");
        flow.Cancel();
        Test(flow.Advance() == DemoQuestionFlow.Phase.Idle && flow.CurrentReply is null && flow.LastReply == previous, "Cancel prevents late response and preserves previous follow-up");

        var badge = Find<Border>("DockBadge");
        var expanded = Find<Border>("ExpandedContent");
        var listening = Find<Border>("ListeningPill");
        var root = (FrameworkElement)window.Content;
        Size MeasureHost()
        {
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = root.DesiredSize;
            root.Arrange(new Rect(size));
            // The host adds a fixed margin around the capsule for its glow; compare the capsule itself.
            var glow = ((FrameworkElement)root).Margin;
            return new Size(size.Width - glow.Left - glow.Right, size.Height - glow.Top - glow.Bottom);
        }
        var compactSize = MeasureHost();
        Test(window.SizeToContent == SizeToContent.WidthAndHeight && badge.Width == MainWindow.CapsuleSize.IdleWidth && badge.Height == MainWindow.CapsuleSize.Height &&
             expanded.Visibility == Visibility.Collapsed && Math.Abs(compactSize.Width - MainWindow.CapsuleSize.IdleWidth) < 1 && Math.Abs(compactSize.Height - MainWindow.CapsuleSize.Height) < 1,
             "Top-center capsule uses a compact content-sized host");
        window.PlaceAtTopCenter();
        Test(Math.Abs(window.Left + root.Margin.Left + compactSize.Width / 2 - (SystemParameters.WorkArea.Left + SystemParameters.WorkArea.Width / 2)) < 1 &&
             window.Top + root.Margin.Top == SystemParameters.WorkArea.Top + 8, "Capsule anchors to top center of work area");
        Test(window.SelectedSource == null, "No capture source selected by default");
        var silentPlayback = new AudioSessionDiscovery.DetectedSource(
            new AudioSource(501, DateTime.UtcNow, "Silent app"), false, 0);
        var otherPlayback = new AudioSessionDiscovery.DetectedSource(
            new AudioSource(502, DateTime.UtcNow, "Other app"), true, .4f);
        window.ShowDetectedSources([silentPlayback], null);
        Test(window.SelectedSource == null &&
             Find<TextBlock>("SessionDetail").Text.Contains("Waiting for an app"),
             "Silent stream is detected without selecting it");
        window.ShowDetectedSources([silentPlayback, otherPlayback], otherPlayback.Source);
        Test(window.SelectedSource == otherPlayback.Source &&
             Find<TextBlock>("SessionDetail").Text.Contains(otherPlayback.Source.Label),
             "Playing source identity is presented by the panel");
        var secondPlayback = silentPlayback with { HasSignal = true, Peak = .3f };
        window.ShowDetectedSources([secondPlayback, otherPlayback], null);
        Test(window.SelectedSource == null && Find<TextBlock>("SessionDetail").Text.Contains("Multiple audio sources"),
             "Ambiguous simultaneous playback is presented truthfully");
        window.ShowDetectedSources([], null);
        Test(window.SelectedSource == null && Find<TextBlock>("SessionDetail").Text.Contains("Waiting for an app"),
             "Expired playback source clears automatic selection");
        window.SetExpanded(true);
        var expandedSize = MeasureHost();
        Test(expanded.Visibility == Visibility.Visible && Math.Abs(expandedSize.Width - 356) < 1 && expandedSize.Height > compactSize.Height &&
             Grid.GetRow(expanded) == 1 && Grid.GetRow(badge) == 0, "Panel expands downward and host grows to fit");
        window.SetExpanded(false);
        Test(MeasureHost() == compactSize, "Collapse restores compact host size");
        window.OpenQuestionComposer(null, focus: false);
        Find<TextBox>("QuestionInput").Text = "Test question";
        window.SetQuestionStatus(QuestionUiState.Thinking, "Demo only");
        Test(window.QuestionState == QuestionUiState.Thinking && expanded.Visibility == Visibility.Collapsed &&
             Find<System.Windows.Shapes.Path>("CapsuleSpinner").Visibility == Visibility.Visible &&
             Find<TextBlock>("CapsuleStateText").Text == "Demo thinking" &&
             Find<TextBox>("QuestionInput").Text == "Test question" && Math.Abs(MeasureHost().Width - MainWindow.CapsuleSize.BusyWidth) < 1,
             "Thinking uses a labeled compact spinner without clearing the composer");
        window.SetQuestionStatus(QuestionUiState.Transcribing, "Groq transcription in progress");
        Test(window.QuestionState == QuestionUiState.Transcribing &&
             Find<TextBlock>("CapsuleStateText").Text == "Transcribing" &&
             Find<System.Windows.Shapes.Path>("CapsuleSpinner").Visibility == Visibility.Visible &&
             expanded.Visibility == Visibility.Collapsed, "Real transcription has a distinct compact processing state");
        window.SetQuestionStatus(QuestionUiState.Responding, "Demo response only");
        Test(expanded.Visibility == Visibility.Visible && Find<System.Windows.Shapes.Path>("CapsuleSpinner").Visibility == Visibility.Collapsed &&
             Find<TextBlock>("CapsuleStateText").Text == "Demo response", "Responding reopens the panel and stops the spinner");
        window.SetQuestionStatus(QuestionUiState.FollowUp, "Ask another question");
        Test(expanded.Visibility == Visibility.Visible && Find<TextBlock>("CapsuleStateText").Text == "Follow-up", "Follow-up keeps the conversation open");
        window.SetQuestionStatus(QuestionUiState.Error, "Microphone unavailable");
        Test(Find<TextBlock>("CapsuleStateText").Text == "Error" &&
             Find<TextBlock>("HotkeyLabel").Text == "Microphone unavailable" &&
             ((System.Windows.Media.SolidColorBrush)Find<System.Windows.Shapes.Ellipse>("TabDot").Fill).Color == System.Windows.Media.Color.FromRgb(255, 106, 92),
             "Error has a truthful reason and danger indicator");
        window.SetQuestionStatus(QuestionUiState.Thinking, "Demo only");
        window.SetExpanded(false);
        window.SetQuestionStatus(QuestionUiState.Ready, "Ready");
        Test(expanded.Visibility == Visibility.Collapsed && Find<System.Windows.Shapes.Path>("CapsuleSpinner").Visibility == Visibility.Collapsed &&
             Math.Abs(MeasureHost().Width - MainWindow.CapsuleSize.IdleWidth) < 1, "Canceling thinking returns to idle without reopening the composer");
        window.ApplyPreferences(restored);
        window.SetQuestionStatus(QuestionUiState.Thinking, "Demo only");
        Test(((System.Windows.Media.RotateTransform)Find<System.Windows.Shapes.Path>("CapsuleSpinner").RenderTransform).Angle == 0,
             "Reduced-motion thinking displays a static indicator");
        window.SetQuestionStatus(QuestionUiState.Ready, "Ready");
        window.ApplyPreferences(defaults);
        window.SetExpanded(true);
        window.SetAutomaticCapturePaused(false);
        Test(Find<Button>("ChooseSourceButton").Visibility == Visibility.Collapsed &&
             (string)Find<Button>("SessionActionButton").Content == "Pause automatic capture",
             "Automatic capture requires no app picker or Start button");
        var list = Find<ListBox>("SourceList");
        var source = new AudioSource(123, DateTime.UtcNow, "Test source");
        list.ItemsSource = new[] { source };
        list.SelectedItem = source;
        Test(window.SelectedSource == source && list.Visibility == Visibility.Collapsed, "Explicit source selection");
        session.Start();
        window.SetSessionStatus("Capturing audio", "Test source | 10.0s received | Audio detected", recording: true);
        Test(badge.Height == MainWindow.CapsuleSize.Height && Find<StackPanel>("CaptureDots").Visibility == Visibility.Visible,
            "Recording state shows amber indicators");
        Test(!Find<Button>("ChooseSourceButton").IsEnabled, "Source locked during active session");
        window.SetVoiceCaptureActive(true);
        window.SetQuestionStatus(QuestionUiState.Listening, "Listening locally");
        window.SetMicLevel(9000);
        var bars = Find<StackPanel>("MicBars");
        Test(listening.Width == MainWindow.CapsuleSize.ListenWidth && listening.Height == MainWindow.CapsuleSize.Height && listening.Visibility == Visibility.Visible &&
             expanded.Visibility == Visibility.Collapsed &&
             Find<System.Windows.Shapes.Ellipse>("ListeningCaptureDot").Visibility == Visibility.Visible &&
             ((System.Windows.Shapes.Rectangle)bars.Children[3]).Height > 4, "Live listening pill retains capture indicator");
        Test(Find<TextBlock>("ListeningText").Text == "Listening" && Find<TextBlock>("ListeningHint").Text == "Release to send" &&
             Find<Button>("ListeningStopButton").Visibility == Visibility.Collapsed, "Hold mode shows release-to-send instruction");
        window.SetVoiceCaptureActive(false);
        Test(bars.Children.OfType<System.Windows.Shapes.Rectangle>().All(b => b.Height == 4), "Stopping resets each capsule waveform bar immediately");
        window.SetVoiceCaptureActive(true, continuous: true);
        Test(bars.Children.OfType<System.Windows.Shapes.Rectangle>().All(b => b.Height == 4), "New listening session begins with no stale amplitude");
        window.SetQuestionStatus(QuestionUiState.Listening, "Hands-free test");
        Test(Find<TextBlock>("ListeningText").Text == "Hands-free" && Find<TextBlock>("ListeningHint").Text == "Alt + X to stop" &&
             Find<Button>("ListeningStopButton").Visibility == Visibility.Visible && expanded.Visibility == Visibility.Collapsed,
             "Double-tap mode shows hands-free listening capsule and stop control");
        bool stopRequested = false;
        window.StopVoiceRequested += () => stopRequested = true;
        Find<Button>("ListeningStopButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(stopRequested, "Hands-free stop button requests voice submission");
        window.SetVoiceCaptureActive(false);
        Test(badge.Visibility == Visibility.Visible && expanded.Visibility == Visibility.Visible && listening.Visibility == Visibility.Collapsed,
             "Stopping capture restores normal panel");
        session.Pause();
        Test(badge.Height == MainWindow.CapsuleSize.Height && Find<StackPanel>("CaptureDots").Visibility == Visibility.Collapsed,
            "Paused state removes amber indicator");
        session.Stop();
        window.SetExpanded(true);
        window.SetAutomaticCapturePaused(true);
        Test((string)Find<Button>("SessionActionButton").Content == "Resume automatic capture" &&
             !Find<Button>("StopSessionButton").IsEnabled, "Stop pauses future automatic capture");
        window.ClearSelectedSource();
        Test(window.SelectedSource is null, "Source can be cleared after stop");
        var context = new QuestionContext((nint)42, 123, "TutorialApp", "Test tutorial", DateTimeOffset.UtcNow);
        window.OpenQuestionComposer(context, focus: false);
        Test(Find<StackPanel>("QuestionComposer").Visibility == Visibility.Visible &&
             Find<Border>("SessionCard").Visibility == Visibility.Collapsed &&
             Find<TextBlock>("QuestionContextLabel").Text == "Context: TutorialApp" && window.SelectedSource is null,
             "Question composer opens with automatic context and no capture selection");
        string? submitted = null;
        window.TypedQuestionSubmitted += value => submitted = value;
        var question = Find<TextBox>("QuestionInput");
        question.Text = "  Explain this code  ";
        window.SubmitTypedQuestion();
        Test(submitted == "Explain this code" && question.Text.Length == 0, "Typed question submitted and cleared locally");
        submitted = null;
        window.SubmitTypedQuestion();
        Test(submitted is null, "Empty typed question is ignored");
        window.SetVoiceMode(true);
        window.SetMicLevel(12000);
        Test(Find<StackPanel>("VoiceControls").Visibility == Visibility.Visible &&
            ((System.Windows.Shapes.Rectangle)Find<StackPanel>("VoiceMeter").Children[3]).Height > 4,
            "Composer displays real microphone amplitude");
        window.SetVoiceMode(false);
        Test(flow.History.Count == 1 && flow.History[0].Question == "First question", "Cancelled question adds no turn");
        window.ShowConversation(flow);
        for (int i = 0; i < 21; i++)
        {
            flow.Begin($"Follow-up {i}");
            flow.Advance();
            flow.Advance();
        }
        window.RevealLatestTurn();
        window.CloseQuestionComposer();
        window.OpenQuestionComposer(null, focus: false);
        Test(Find<ItemsControl>("Conversation").Items.Count == 20 && flow.History[0].Question == "Follow-up 1" && flow.History[19].Question == "Follow-up 20", "Reopening preserves newest twenty turns in order");
        window.CloseQuestionComposer();
        Test(Find<Border>("SessionCard").Visibility == Visibility.Visible && Find<StackPanel>("QuestionComposer").Visibility == Visibility.Collapsed,
             "Closing the composer restores optional session controls");
        window.OpenQuestionComposer(null, focus: false);
        Test(Find<TextBlock>("QuestionContextLabel").Text.Contains("no external window"), "No fabricated context when foreground unavailable");
        window.CloseQuestionComposer();
        using var icons = new HearlyTrayIcons();
        Test(icons.Get(false, false, false, false).Handle != IntPtr.Zero &&
             icons.Get(true, true, false, false).Handle != IntPtr.Zero, "Signal H tray icon states generated");
        window.AllowClose();
        window.Close();
        app.Shutdown();
    }
}





