using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Hearly.App;
using Hearly.SettingsUi;

internal static class ReleaseScreenChecks
{
    internal static void Run(string chrome, string audio, string fixture, string credentialFile)
    {
        var profile = Path.Combine(Path.GetTempPath(), "Hearly-Capture-Policy-Acceptance");
        Directory.CreateDirectory(profile);
        var editorIdentity = CaptureAppInventory.FromPath(Environment.ProcessPath!, "Fixture editor");
        var policyPath = Path.Combine(profile, "capture-permissions.json");
        var policy = new CapturePermissions(policyPath);
        Require(policy.Set(editorIdentity, CapturePermission.Blocked, out _), "The editor is disabled for automatic capture");
        bool upgrading = File.Exists(Path.Combine(profile, "capture-setup-complete"));
        var savedTranscript = Directory.Exists(Path.Combine(profile, "Transcripts"))
            ? Directory.GetFiles(Path.Combine(profile, "Transcripts"), "*.json")
                .ToDictionary(path => path, path => System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))
            : new Dictionary<string, byte[]>();
        var preferences = HearlySettings.Load(Path.Combine(profile, "settings.json"), out _);
        preferences.AllowVisualUploads = true;
        Require(preferences.Save(Path.Combine(profile, "settings.json"), out _), "Visual uploads are enabled in the isolated fixture preferences");
        foreach (var name in new[] { "OPENAI_API_KEY", "GROQ_API_KEY" })
        {
            if (ApiCredentials.ReadValue(credentialFile, name) is { Length: > 0 } key)
                Environment.SetEnvironmentVariable(name, key);
        }

        Directory.CreateDirectory(fixture);
        string page = Path.Combine(fixture, "lecture.html");
        File.Copy(audio, Path.Combine(fixture, "lecture.wav"), true);
        File.WriteAllText(page, """
            <!doctype html><meta charset=utf-8><title>Hearly Release Chrome lecture</title>
            <body style="background:#135a88;color:white;font:30px system-ui">
            <h1>Sliding window lecture</h1>
            <audio id="audio" autoplay loop></audio>
            <script>
            const audio = document.querySelector('audio');
            audio.volume = 0.12;
            audio.src = "lecture.wav";
            audio.play();
            </script>
            """);
        string extra = Path.Combine(fixture, "second.html");
        File.WriteAllText(extra, "<title>Hearly Release second Chrome window</title><h1>Separate test window</h1>");

        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var observations = new List<AutomaticScreenObservation>();
        app.AutomaticScreenObserved += (observation, _) => observations.Add(observation);
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            Process? browser = null, editor = null;
            try
            {
                var window = await WaitFor(() => app.MainWindow as MainWindow, "Hearly capsule");
                if (!upgrading)
                {
                    var setup = await WaitFor(() => window.SettingsPageContent as SettingsView, "first-run Apps view");
                    var chromeToggle = await WaitFor(() => Descendants<CheckBox>(setup).FirstOrDefault(toggle =>
                        AutomationProperties.GetName(toggle).Contains("Google Chrome", StringComparison.OrdinalIgnoreCase)),
                        "the detected browser default in production setup");
                    Require(chromeToggle.IsChecked == true && setup.CurrentPage == SettingsPage.Apps,
                        "Fresh production setup preselects detected Chrome on the Apps page");
                    chromeToggle.IsChecked = false;
                    chromeToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    await Task.Delay(1750);
                    chromeToggle = Descendants<CheckBox>(setup).First(toggle =>
                        AutomationProperties.GetName(toggle).Contains("Google Chrome", StringComparison.OrdinalIgnoreCase));
                    Require(chromeToggle.IsChecked == false && !File.Exists(Path.Combine(profile, "capture-setup-complete")),
                        "Production setup allows changes before turning capture on");
                    foreach (var other in Descendants<CheckBox>(setup).Where(toggle => toggle != chromeToggle &&
                        toggle.IsChecked == true && AutomationProperties.GetName(toggle).StartsWith("Capture ")).ToArray())
                    {
                        other.IsChecked = false;
                        other.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    }
                    chromeToggle.IsChecked = true;
                    chromeToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    var finish = Descendants<Button>(setup).First(button => Equals(button.Content, "Turn on") && button.IsVisible);
                    finish.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    await WaitFor(() => File.Exists(Path.Combine(profile, "capture-setup-complete")) ? new object() : null,
                        "saved review");
                    Require(new CapturePermissions(policyPath).Allows(CaptureAppInventory.FromPath(chrome, "Chrome").Id),
                        "Finish setup saves the reviewed Chrome choice");
                    window.HideSettingsPage();
                }
                else
                {
                    Require(savedTranscript.Count > 0 && savedTranscript.All(row => File.Exists(row.Key) &&
                        row.Value.SequenceEqual(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(row.Key)))),
                        "Upgrade preserved the existing transcript files byte for byte");
                    app.OpenCaptureAppSettings();
                    var setup = await WaitFor(() => window.SettingsPageContent as SettingsView, "upgraded Apps view");
                    var chromeToggle = await WaitFor(() => Descendants<CheckBox>(setup).FirstOrDefault(toggle =>
                        AutomationProperties.GetName(toggle).Contains("Google Chrome", StringComparison.OrdinalIgnoreCase)),
                        "the saved Chrome switch in upgraded Settings");
                    Require(chromeToggle.IsChecked == false && !Descendants<Button>(setup)
                            .Any(button => Equals(button.Content, "Turn on") && button.IsVisible),
                        "Restart preserves the rejected Chrome choice and completed setup");
                    chromeToggle.IsChecked = true;
                    chromeToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    window.HideSettingsPage();
                }

                using var metrics = Process.GetCurrentProcess();
                var started = Stopwatch.StartNew();
                var cpuStart = metrics.TotalProcessorTime;
                browser = OpenChrome(chrome, fixture, page, appMode: true);
                var target = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly Release Chrome lecture"), "Chrome lecture window");
                var initial = await WaitFor(() => observations.FirstOrDefault(item => item.Target == target),
                    "automatic Chrome lecture frame", 45);
                var transcriptEvidence = await WaitForAsync(() => app.ReadScreenEvidenceAsync("sliding window", CancellationToken.None),
                    evidence => evidence.Transcript.Any(row => row.CaptureSessionId == initial.CaptureSessionId), "Chrome speech transcript");
                Require(transcriptEvidence.Frames.Any(frame => frame.Observation.Target == target),
                    "Chrome speech retrieves a frame from the same real window and audio session");

                const string title = "Hearly Release disabled editor";
                editor = ScreenWindowChecks.LaunchEditor(title, false);
                var edit = await WaitFor(() => ScreenWindowChecks.FindFixture(title), "silent editor window");
                Require(new CapturePermissions(policyPath).Get(edit.App.Id) == CapturePermission.Blocked,
                    "The foreground editor stays disabled for automatic capture");
                await FocusFixtureAsync(edit.Handle);

                var watch = Stopwatch.StartNew();
                Key(0x12, false);
                Key(0x58, false);
                Key(0x58, true);
                Key(0x12, true);
                var composer = (StackPanel)window.FindName("QuestionComposer");
                await WaitFor(() => composer.IsVisible ? composer : null, "Alt+X question composer", 12);
                ((TextBox)window.FindName("QuestionInput")).Text = "Explain this screen. Quote the visible marker name and value.";
                Descendants<Button>(composer).First(button => Equals(button.Content, "Ask"))
                    .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var conversation = (ItemsControl)window.FindName("Conversation");
                var reply = await WaitFor(() => conversation.Items.OfType<DemoQuestionFlow.Turn>().LastOrDefault(),
                    "real visual model answer", 50);
                Require(reply.Reply.Contains("hearlyScreenMarker", StringComparison.OrdinalIgnoreCase) &&
                    reply.Reply.Contains("712", StringComparison.Ordinal), "Real Alt+X on the blocked silent editor returns its visible marker");
                Require(observations.All(item => item.Target.App.Id == target.App.Id) &&
                    observations.Count(item => item.CapturedAt >= initial.CapturedAt) > 1,
                    "The explaining request leaves Chrome as the automatic capture source");
                Console.WriteLine($"Live explanation took {watch.Elapsed.TotalSeconds:F2} s. " +
                    $"Candidates {observations.Count}, mean capture check {observations.Average(item => item.CheckDuration.TotalMilliseconds):F1} ms, " +
                    $"host peak working set {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576d:F1} MiB.");

                if (upgrading)
                {
                    var wait = initial.CapturedAt.AddSeconds(60) - DateTimeOffset.UtcNow;
                    if (wait > TimeSpan.Zero) await Task.Delay(wait);
                    int retained = app.ReadAutomaticScreenHistory().Count;
                    Require(observations.Count >= 30 && retained <= 2,
                        "A static Chrome slide does not fill history after one real minute");
                    metrics.Refresh();
                    Console.WriteLine($"Static slide: {observations.Count} candidates, {retained} retained. " +
                        $"Host average CPU {(metrics.TotalProcessorTime - cpuStart).TotalSeconds /
                            started.Elapsed.TotalSeconds / Environment.ProcessorCount * 100:F2}%.");
                    Require(app.InvokeAcceptanceTrayAction("Pause automatic capture"), "Paused from the real tray menu action");
                    int pausedCount = observations.Count;
                    await Task.Delay(2500);
                    Require(observations.Count == pausedCount, "Tray pause stopped new automatic frames");
                    Require(app.InvokeAcceptanceTrayAction("Resume automatic capture"), "Resumed from the real tray menu action");
                    await WaitFor(() => observations.Skip(pausedCount).FirstOrDefault(item =>
                        item.Target == target && item.CaptureSessionId != initial.CaptureSessionId), "the resumed Chrome capture");
                    Require(true, "Tray resume started a fresh session for the approved Chrome window");
                }

                using var second = OpenChrome(chrome, fixture, extra, appMode: false);
                var secondWindow = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly Release second Chrome window"), "second Chrome window");
                Require(ScreenWindowTarget.ResolveAutomatic(initial.Source, initial.Target.App).Status == ScreenWindowStatus.WindowAmbiguous,
                    "Two browser windows make the running Chrome source ambiguous");
                await Task.Delay(1400);
                int count = observations.Count;
                await Task.Delay(2300);
                Require(observations.Count == count, "Ambiguous Chrome produces no candidate for either window");
                PostMessage(secondWindow.Handle, 0x0010, 0, 0);
                await WaitFor(() => observations.Skip(count).FirstOrDefault(item => item.Target == target),
                    "automatic capture returning to the original window");

                app.OpenCaptureAppSettings();
                var apps = await WaitFor(() => window.SettingsPageContent as SettingsView, "production Apps Page");
                var toggle = await WaitFor(() => Descendants<CheckBox>(apps).FirstOrDefault(check =>
                    AutomationProperties.GetName(check).Contains("Google Chrome", StringComparison.OrdinalIgnoreCase) && check.IsChecked == true),
                    "the live Chrome permission switch");
                toggle.IsChecked = false;
                toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                count = observations.Count;
                await Task.Delay(3500);
                Require(observations.Count == count && !new CapturePermissions(policyPath).Allows(target.App.Id),
                    "Revoking Chrome in production Settings stops new frames and stays off when reloaded");
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                if (editor is not null) { if (!editor.HasExited) editor.Kill(); editor.Dispose(); }
                if (browser is not null) { if (!browser.HasExited) browser.Kill(entireProcessTree: true); browser.Dispose(); }
                app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run();
        if (failure is not null) throw failure;
    }

    private static Process OpenChrome(string chrome, string fixture, string page, bool appMode)
    {
        var launch = new ProcessStartInfo(chrome) { UseShellExecute = false };
        launch.ArgumentList.Add("--user-data-dir=" + Path.Combine(fixture, "chrome-profile"));
        launch.ArgumentList.Add("--no-first-run");
        launch.ArgumentList.Add("--no-default-browser-check");
        launch.ArgumentList.Add("--disable-extensions");
        launch.ArgumentList.Add("--autoplay-policy=no-user-gesture-required");
        var uri = new Uri(page).AbsoluteUri;
        launch.ArgumentList.Add(appMode ? "--app=" + uri : "--new-window");
        if (!appMode) launch.ArgumentList.Add(uri);
        return Process.Start(launch) ?? throw new InvalidOperationException("Unable to open Chrome fixture.");
    }

    private static async Task FocusFixtureAsync(nint target)
    {
        Require(SetWindowPos(target, -1, 0, 0, 0, 0, 0x13) && GetWindowRect(target, out _), "Located silent editor fixture");
        GetWindowRect(target, out var bounds);
        Require(GetCursorPos(out var old), "Read cursor position for restoration");
        try
        {
            var center = new Point { X = (bounds.Left + bounds.Right) / 2, Y = (bounds.Bottom + bounds.Top) / 2 };
            SetCursorPos(center.X, center.Y);
            Require(GetAncestor(WindowFromPoint(center), 2) == target, "The click targets only the silent editor fixture");
            mouse_event(2, 0, 0, 0, 0);
            mouse_event(4, 0, 0, 0, 0);
            await WaitFor(() => GetForegroundWindow() == target ? new object() : null, "the isolated editor receiving focus", 6);
            Require(GetForegroundWindow() == target, "The disabled silent editor is foreground before Alt+X");
        }
        finally
        {
            SetWindowPos(target, -2, 0, 0, 0, 0, 0x13);
            SetCursorPos(old.X, old.Y);
        }
    }

    private static void Key(byte code, bool up) => keybd_event(code, 0, up ? 2u : 0u, 0);
    private static async Task<T> WaitFor<T>(Func<T?> get, string name, int seconds = 20) where T : class
    {
        var watch = Stopwatch.StartNew();
        do
        {
            if (get() is { } value) return value;
            await Task.Delay(140);
        } while (watch.Elapsed.TotalSeconds < seconds);
        throw new InvalidOperationException("Timed out waiting for " + name);
    }

    private static async Task<T> WaitForAsync<T>(Func<Task<T>> get, Func<T, bool> passes, string name)
    {
        var watch = Stopwatch.StartNew();
        do
        {
            var value = await get();
            if (passes(value)) return value;
            await Task.Delay(300);
        } while (watch.Elapsed.TotalSeconds < 65);
        throw new InvalidOperationException("Timed out waiting for " + name);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        if (node is T match) yield return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(node, i))) yield return child;
    }

    private static void Require(bool passed, string text)
    {
        if (!passed) throw new InvalidOperationException("FAIL: " + text);
        Console.WriteLine("PASS: " + text);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Point { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, uint data, nuint extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}
