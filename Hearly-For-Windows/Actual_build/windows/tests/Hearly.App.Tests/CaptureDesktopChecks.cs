using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using Hearly.App;
using Hearly.Listen;

internal static class CaptureDesktopChecks
{
    internal static void Run(string playerScript, string shell, string? louderPlayer = null, string? audio = null)
    {
        var testDirectory = Path.Combine(Path.GetTempPath(), "Hearly-Capture-Policy-Acceptance");
        if (File.Exists(Path.Combine(testDirectory, "capture-setup-complete")))
            throw new InvalidOperationException("Use a clean capture-acceptance profile.");
        var routeSignal = Environment.GetEnvironmentVariable("HEARLY_TEST_ROUTE_SIGNAL");
        bool includeScreens = Environment.GetEnvironmentVariable("HEARLY_TEST_SCREEN_LIFECYCLE") == "1";
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Exception? failure = null;
        var visual = new List<AutomaticScreenObservation>();
        bool includeSampling = Environment.GetEnvironmentVariable("HEARLY_TEST_SCREEN_SAMPLING") == "1";
        var slideColors = new HashSet<int>();
        if (includeScreens) app.AutomaticScreenObserved += (observation, frame) =>
        {
            visual.Add(observation);
            if (includeSampling)
            {
                var pixels = frame.Pixels.Span;
                int center = (frame.Width * (frame.Height / 2) + frame.Width / 2) * 4;
                slideColors.Add(pixels[center + 2] << 16 | pixels[center + 1] << 8 | pixels[center]);
            }
        };
        app.Startup += async (_, _) =>
        {
            Process? player = null;
            Process? competing = null;
            Process? editor = null;
            try
            {
                var setup = await WaitFor(() => app.Windows.OfType<CaptureAppSettingsWindow>().FirstOrDefault(),
                    "first-run capture setup");
                var defaultBoxes = Descendants<CheckBox>(setup).Where(box => box.IsChecked == true).ToArray();
                Require(defaultBoxes.Length > 0, "First run preselects installed default apps");
                Require(Descendants<CheckBox>(setup).FirstOrDefault()?.IsChecked == true,
                    "First run shows enabled apps first");
                while (Descendants<CheckBox>(setup).FirstOrDefault(box => box.IsChecked == true) is { } box)
                {
                    var peer = (IToggleProvider)new CheckBoxAutomationPeer(box);
                    peer.Toggle();
                    // A toggle pattern only changes the check state. Raise the button click the same
                    // way a WPF checkbox does after its state changes.
                    box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }
                var start = new ProcessStartInfo(shell) { UseShellExecute = false, CreateNoWindow = true };
                if (audio is not null)
                {
                    start.ArgumentList.Add(audio);
                    start.ArgumentList.Add("0.4");
                }
                else
                {
                start.ArgumentList.Add("-NoProfile");
                start.ArgumentList.Add("-File");
                start.ArgumentList.Add(playerScript);
                }
                player = Process.Start(start) ?? throw new InvalidOperationException("Could not start test playback.");
                await Task.Delay(4000);
                Require(CountRows(testDirectory, player.Id) == 0 &&
                    !app.Windows.OfType<CaptureOfferWindow>().Any(), "Reviewing first-run setup keeps capture and offers off during playback");
                Require(!File.Exists(Path.Combine(testDirectory, "capture-permissions.json")),
                    "Setup toggles stay in review until Finish setup");
                Invoke(setup, "Finish setup");
                var prompt = await WaitFor(() => app.Windows.OfType<CaptureOfferWindow>().FirstOrDefault(), "new-app offer");
                Require(CountRows(testDirectory, player.Id) == 0, "Unapproved live playback produces zero transcripts");
                Require(app.Windows.OfType<CaptureOfferWindow>().Count() == 1 &&
                    Descendants<Button>(prompt).Select(button => button.Content).OfType<string>()
                        .SequenceEqual(["Allow", "Not now", "Never for this app"]),
                    "Sustained playback shows one offer with all three choices");
                Invoke(prompt, "Allow");
                if (includeSampling) File.WriteAllText(Environment.GetEnvironmentVariable("HEARLY_TEST_SLIDE_SIGNAL")!, "");
                if (louderPlayer is not null && audio is not null)
                {
                    var loud = new ProcessStartInfo(louderPlayer) { UseShellExecute = false, CreateNoWindow = true };
                    loud.ArgumentList.Add(audio);
                    loud.ArgumentList.Add("1");
                    competing = Process.Start(loud) ?? throw new InvalidOperationException("The competing player did not start.");
                }
                var pid = player.Id;
                await WaitFor(() => CountRows(testDirectory, pid) > 0 ? new object() : null, "saved fixture transcript", 85);
                Require(CountRows(testDirectory, pid) > 0, "Allow starts the real Windows loopback and saves a local transcript");

                if (competing is not null)
                {
                    var competitorId = CaptureAppInventory.Resolve(AudioSource.FromProcess(competing))?.Id
                        ?? throw new InvalidOperationException("Could not resolve the competing player.");
                    var approvedId = CaptureAppInventory.Resolve(AudioSource.FromProcess(player))?.Id;
                    Require(approvedId is not null && !competitorId.Equals(approvedId, StringComparison.OrdinalIgnoreCase),
                        "Separate desktop executables have separate permission identities");
                    var policy = new CapturePermissions(Path.Combine(testDirectory, "capture-permissions.json"));
                    Require(!policy.Allows(competitorId), "Louder fixture remains unapproved during simultaneous playback");
                    Require(!competing.HasExited && !player.HasExited && CountRows(testDirectory, competing.Id) == 0,
                        "Simultaneous louder unapproved playback supplies zero transcripts");
                    app.Windows.OfType<CaptureOfferWindow>().FirstOrDefault()?.Close();
                }

                if (includeScreens)
                {
                    var initial = await WaitFor(() => visual.FirstOrDefault(), "approved player's automatic frame");
                    Require(initial.Source.ProcessId == pid && initial.Target.Owner.ProcessId == pid &&
                        CaptureSessions(testDirectory, pid).Contains(initial.CaptureSessionId),
                        "Automatic frame HWND, source PID and session ID match the live transcript source");
                    const string editorTitle = "Hearly silent question fixture";
                    editor = ScreenWindowChecks.LaunchEditor(editorTitle, false);
                    var editorTarget = await WaitFor(() => ScreenWindowChecks.FindFixture(editorTitle), "silent question editor");
                    var context = new QuestionContext(editorTarget.Handle, editor.Id, "Fixture editor",
                        editorTitle, DateTimeOffset.UtcNow) { ScreenTarget = editorTarget };
                    await ScreenQuestionChecks.VerifyLiveRequestAsync(app, context, CancellationToken.None);
                    Require(editorTarget.Owner.ProcessId != pid && visual.All(frame => frame.Source.ProcessId == pid),
                        "One explicit silent-editor image preserves the automatic player's source");

                    if (includeSampling)
                    {
                        await WaitFor(() => slideColors.Contains(0x00008b) && slideColors.Contains(0x006400) ? new object() : null,
                            "passive slide change");
                        Require(visual.Any(frame => frame.Reason == ScreenCaptureReason.Periodic),
                            "A hands-free slide change produces a periodic candidate with changed pixels");
                        await WaitFor(() => app.ReadAutomaticScreenHistory().Count == 2 ? new object() : null,
                            "both lecture slides retained");
                        Require(app.ReadAutomaticScreenHistory().Count == 2,
                            "The unchanged slide and the changed slide each occupy one history entry");
                        await ExerciseInputAsync(initial.Target.Handle, visual);
                        Console.WriteLine($"Screen candidates: {visual.Count}, mean check {visual.Average(frame => frame.CheckDuration.TotalMilliseconds):F1} ms.");
                    }
                }

                if (routeSignal is not null)
                {
                    var firstSessions = CaptureSessions(testDirectory, pid).ToHashSet();
                    File.WriteAllText(routeSignal, "");
                    await WaitFor(() => CaptureSessions(testDirectory, pid).Except(firstSessions).Any() ? new object() : null,
                        "a new capture session after output route change", 85);
                    Require(!player.HasExited, "Changing the output route restarts the capture session for the same live app");
                }

                app.OpenCaptureAppSettings();
                var settings = await WaitFor(() => app.Windows.OfType<CaptureAppSettingsWindow>().FirstOrDefault(),
                    "capture settings");
                var playerId = CaptureAppInventory.Resolve(AudioSource.FromProcess(player))?.Id
                    ?? throw new InvalidOperationException("Could not resolve the approved player.");
                var approved = Descendants<CheckBox>(settings).Single(box =>
                    System.Windows.Automation.AutomationProperties.GetHelpText(box).Equals(playerId, StringComparison.OrdinalIgnoreCase));
                Require(approved.IsChecked == true, "Settings shows the approved player enabled");
                ((IToggleProvider)new CheckBoxAutomationPeer(approved)).Toggle();
                approved.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                int saved = CountRows(testDirectory, pid);
                int screenCount = visual.Count;
                await Task.Delay(6000);
                Require(CountRows(testDirectory, pid) == saved, "Revocation stops saving new text while the fixture is still playing");
                Require(new CapturePermissions(Path.Combine(testDirectory, "capture-permissions.json"))
                    .Get(playerId) == CapturePermission.Blocked,
                    "Revocation is still off after refreshing saved choices");
                if (includeScreens)
                    Require(visual.Count == screenCount, "Revocation prevents any later automatic frame from the playing source");
                settings.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                if (editor is not null)
                {
                    if (!editor.HasExited) editor.Kill();
                    editor.Dispose();
                }
                if (competing is not null)
                {
                    if (!competing.HasExited) competing.Kill();
                    competing.Dispose();
                }
                if (player is not null)
                {
                    if (!player.HasExited) player.Kill();
                    player.Dispose();
                }
                app.Shutdown(failure is null ? 0 : 1);
            }
        };
        _ = app.Run();
        if (failure is not null) throw failure;
    }

    private static async Task ExerciseInputAsync(nint fixture, List<AutomaticScreenObservation> observations)
    {
        Require(SetWindowPos(fixture, -1, 0, 0, 0, 0, 0x13) &&
            GetWindowRect(fixture, out _) && GetCursorPos(out _), "The isolated fixture can be located");
        GetWindowRect(fixture, out var bounds);
        GetCursorPos(out var original);
        try
        {
            var center = new Point { X = (bounds.Left + bounds.Right) / 2, Y = (bounds.Top + bounds.Bottom) / 2 };
            SetCursorPos(center.X, center.Y);
            Require(GetAncestor(WindowFromPoint(center), 2) == fixture, "The pointer is over the fixture window");
            if (GetForegroundWindow() != fixture)
            {
                mouse_event(0x0002, 0, 0, 0, 0);
                mouse_event(0x0004, 0, 0, 0, 0);
            }
            await WaitFor(() => GetForegroundWindow() == fixture ? new object() : null, "the fixture gaining foreground", 5);

            int before = observations.Count;
            keybd_event(0xBA, 0, 0, 0);
            keybd_event(0xBA, 0, 2, 0);
            var typing = await WaitFor(() => observations.Skip(before).FirstOrDefault(
                frame => frame.Reason == ScreenCaptureReason.TypingPaused), "a real keyboard-pause candidate");
            Require(typing.Target.Handle == fixture, "A real keyboard event in the fixture produces a typing-pause candidate");

            before = observations.Count;
            Require(GetAncestor(WindowFromPoint(center), 2) == fixture, "The wheel event is over the fixture");
            mouse_event(0x0800, 0, 0, unchecked((uint)-120), 0);
            var scroll = await WaitFor(() => observations.Skip(before).FirstOrDefault(
                frame => frame.Reason == ScreenCaptureReason.ScrollSettled), "a real wheel candidate");
            Require(scroll.Target.Handle == fixture, "A real scroll event in the fixture produces a settled-scroll candidate");
        }
        finally
        {
            SetWindowPos(fixture, -2, 0, 0, 0, 0, 0x13);
            SetCursorPos(original.X, original.Y);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Point { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint value, nuint extra);

    internal static void VerifyRestart(string fixture, string audio)
    {
        var directory = Path.Combine(Path.GetTempPath(), "Hearly-Capture-Policy-Acceptance");
        var rowsBefore = Directory.EnumerateFiles(Path.Combine(directory, "Transcripts"), "*.json")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (rowsBefore.Count == 0) throw new InvalidOperationException("A previously approved fixture transcript is required.");
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            Process? player = null;
            try
            {
                var start = new ProcessStartInfo(fixture) { UseShellExecute = false, CreateNoWindow = true };
                start.ArgumentList.Add(audio);
                start.ArgumentList.Add("1");
                player = Process.Start(start) ?? throw new InvalidOperationException("Could not start the revoked player.");
                await Task.Delay(9000);
                Require(!player.HasExited && CountRows(directory, player.Id) == 0, "Restart keeps the revoked app out of transcription");
                Require(!app.Windows.OfType<CaptureAppSettingsWindow>().Any() &&
                    !app.Windows.OfType<CaptureOfferWindow>().Any(), "Restart neither reopens setup nor offers a blocked app");
                Require(rowsBefore.All(File.Exists), "Restart preserves existing transcript files");
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                if (player is not null)
                {
                    if (!player.HasExited) player.Kill();
                    player.Dispose();
                }
                app.Shutdown(failure is null ? 0 : 1);
            }
        };
        _ = app.Run();
        if (failure is not null) throw failure;
    }

    private static int CountRows(string directory, int pid) => CaptureSessions(directory, pid).Count();

    private static IEnumerable<Guid> CaptureSessions(string directory, int pid)
    {
        var store = Path.Combine(directory, "Transcripts");
        if (!Directory.Exists(store)) yield break;
        foreach (var file in Directory.EnumerateFiles(store, "*.json"))
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(file));
            if (json.RootElement.GetProperty("Source").GetProperty("ProcessId").GetInt32() == pid)
                yield return json.RootElement.GetProperty("CaptureSessionId").GetGuid();
        }
    }

    private static async Task<T> WaitFor<T>(Func<T?> find, string label, int seconds = 20) where T : class
    {
        var timer = Stopwatch.StartNew();
        do
        {
            if (find() is { } result) return result;
            await Task.Delay(150);
        } while (timer.Elapsed < TimeSpan.FromSeconds(seconds));
        throw new InvalidOperationException($"Timed out waiting for {label}.");
    }

    private static void Invoke(Window window, string label)
    {
        var button = Descendants<Button>(window).Single(button => Equals(button.Content, label));
        ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(root, index))) yield return child;
    }

    private static void Require(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException($"FAIL: {label}");
        Console.WriteLine($"PASS: {label}");
    }
}

