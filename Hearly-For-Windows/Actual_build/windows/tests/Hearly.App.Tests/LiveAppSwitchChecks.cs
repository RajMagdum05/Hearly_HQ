using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Hearly.App;
using Hearly.Listen;
using Hearly.SettingsUi;

internal static class LiveAppSwitchChecks
{
    internal static void Run(string playerPath, string audioPath, bool restart)
    {
        var profile = Path.Combine(Path.GetTempPath(), "Hearly-Capture-Policy-Acceptance");
        Directory.CreateDirectory(profile);
        var policyPath = Path.Combine(profile, "capture-permissions.json");
        var transcriptDirectory = Path.Combine(profile, "Transcripts");
        var store = new LocalTranscriptStore(transcriptDirectory);
        var policy = new CapturePermissions(policyPath);
        if (!restart)
        {
            foreach (var installed in CaptureAppInventory.ScanInstalled().Where(item => item.EnabledByDefault))
                Check(policy.Set(installed.App, CapturePermission.Blocked, out _), "Isolated default is off: " + installed.App.DisplayName);
            File.WriteAllText(Path.Combine(profile, "capture-setup-complete"), "");
        }

        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var frames = new List<(AutomaticScreenObservation Info, bool FixturePixels)>();
        app.AutomaticScreenObserved += (info, frame) =>
        {
            int center = (frame.Width * (frame.Height / 2) + frame.Width / 2) * 4;
            var pixels = frame.Pixels.Span;
            frames.Add((info, pixels[center] == 139 && pixels[center + 1] == 0 && pixels[center + 2] == 0));
        };

        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            Process? player = null;
            try
            {
                var window = await WaitFor(() => app.MainWindow as MainWindow, "the live Hearly host");
                app.OpenCaptureAppSettings();
                var settings = await WaitFor(() => window.SettingsPageContent as SettingsView, "production Settings > Apps");
                Check(settings.CurrentPage == SettingsPage.Apps, "Opened the production Apps page");
                await Task.Delay(1200);
                Check(frames.Count == 0, "No automatic screenshots before the app starts playback");

                var launch = new ProcessStartInfo(playerPath) { UseShellExecute = false, CreateNoWindow = true };
                launch.ArgumentList.Add(audioPath);
                launch.ArgumentList.Add("0.4");
                player = Process.Start(launch) ?? throw new InvalidOperationException("Could not launch screen and speech fixture.");
                var source = AudioSource.FromProcess(player);
                var target = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly enabled speech fixture"), "the fixture window");
                Check(target.Owner.ProcessId == player.Id && target.Owner.StartedUtc == source.StartedUtc,
                    "Fixture HWND belongs to the live playback process");
                AudioSessionDiscovery.DetectedSource? signal = null;
                for (int attempt = 0; signal is null && attempt < 30; attempt++)
                {
                    signal = (await Task.Run(() => AudioSessionDiscovery.Scan())).FirstOrDefault(item =>
                        item.Source.ProcessId == source.ProcessId && item.HasSignal);
                    if (signal is null) await Task.Delay(170);
                }
                Check(signal is not null, "Windows confirms audible playback from this app before any toggle change");
                var toggle = await WaitFor(() => Descendants<CheckBox>(settings).FirstOrDefault(box =>
                    AutomationProperties.GetName(box) == $"Capture {target.App.DisplayName}"), "the detected app's switch");

                if (restart)
                {
                    Check(new CapturePermissions(policyPath).Allows(target.App.Id) && toggle.IsChecked == true,
                        "After Hearly restart, the app's saved switch is still on");
                    await VerifyCapture(app, store, frames, target, 0);
                    Check(true, "The saved app captures again after restart with no switch interaction");
                    return;
                }

                Check(new CapturePermissions(policyPath).Get(target.App.Id) == CapturePermission.Undecided &&
                    toggle.IsChecked == false, "A newly observed app appears off with no saved grant");
                await Task.Delay(5000);
                Check(frames.Count == 0 && app.ReadAutomaticScreenHistory().Count == 0 &&
                    !store.ReadRecent().Any(row => row.Source.ProcessId == player.Id),
                    "While the new app plays with its switch off, there are zero frames and zero transcripts");

                var enableTime = Stopwatch.StartNew();
                Set(toggle, true);
                await WaitFor(() => frames.Count > 0 ? new object() : null, "first screenshot after enabling");
                Console.WriteLine($"First automatic screenshot after switch-on: {enableTime.Elapsed.TotalSeconds:F2} seconds.");
                await VerifyCapture(app, store, frames, target, 0);
                Check(new CapturePermissions(policyPath).Allows(target.App.Id), "The switch-on choice is saved");
                Check(!player.HasExited && player.Id == source.ProcessId,
                    "The same already-playing process begins capture without restarting Hearly or the app");

                toggle = Descendants<CheckBox>(settings).First(box =>
                    AutomationProperties.GetName(box) == $"Capture {target.App.DisplayName}");
                Set(toggle, false);
                int beforeOff = frames.Count;
                int rowsBeforeOff = store.ReadRecent().Count(row => row.Source.ProcessId == player.Id);
                await Task.Delay(5500);
                Check(!player.HasExited && frames.Count == beforeOff &&
                    store.ReadRecent().Count(row => row.Source.ProcessId == player.Id) == rowsBeforeOff &&
                    !new CapturePermissions(policyPath).Allows(target.App.Id),
                    "Switch-off stops new screenshots and transcripts while the same app stays open and playing");
                Check((await Task.Run(() => AudioSessionDiscovery.Scan())).Any(row =>
                    row.Source.ProcessId == player.Id && row.HasSignal), "Windows still detects the fixture audio after revocation");

                toggle = Descendants<CheckBox>(settings).First(box =>
                    AutomationProperties.GetName(box) == $"Capture {target.App.DisplayName}");
                Set(toggle, true);
                var resumed = await VerifyCapture(app, store, frames, target, beforeOff);
                Check(resumed.CaptureSessionId != frames[0].Info.CaptureSessionId,
                    "Switching the app back on starts a fresh capture session and retains an image");

                if (Environment.GetEnvironmentVariable("HEARLY_TEST_INSTRUMENTAL_AUDIO") is { } instrumental)
                {
                    player.Kill();
                    await player.WaitForExitAsync();
                    player.Dispose();
                    launch.ArgumentList[0] = instrumental;
                    player = Process.Start(launch) ?? throw new InvalidOperationException("Could not launch instrumental playback.");
                    var music = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly enabled speech fixture"),
                        "the instrumental fixture window");
                    Check(music.Owner.ProcessId == player.Id && new CapturePermissions(policyPath).Allows(music.App.Id),
                        "Instrumental playback is enabled for automatic capture");
                    bool playing = false;
                    for (int attempt = 0; !playing && attempt < 30; attempt++)
                    {
                        playing = (await Task.Run(() => AudioSessionDiscovery.Scan())).Any(item =>
                            item.Source.ProcessId == music.Owner.ProcessId && item.HasSignal);
                        if (!playing) await Task.Delay(170);
                    }
                    Check(playing, "Windows meters confirm the enabled app is playing instrumental audio");
                    await Task.Delay(8000);
                    Check(!store.ReadRecent().Any(row => row.Source.ProcessId == music.Owner.ProcessId) &&
                        !frames.Any(item => item.Info.Source.ProcessId == music.Owner.ProcessId) &&
                        !app.ReadAutomaticScreenHistory().Any(item => item.Source.ProcessId == music.Owner.ProcessId),
                        "Instrumental playback with no transcript produces zero automatic screenshot candidates");

                    using var editor = ScreenWindowChecks.LaunchEditor("Hearly explicit silent fixture", false);
                    try
                    {
                        var silent = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly explicit silent fixture"),
                            "the silent editor window");
                        Check(!new CapturePermissions(policyPath).Allows(silent.App.Id), "The silent editor is disabled for automatic capture");
                        var context = new QuestionContext(silent.Handle, silent.Owner.ProcessId, silent.App.DisplayName,
                            "Hearly explicit silent fixture", DateTimeOffset.UtcNow) { ScreenTarget = silent };
                        using var explicitFrame = await app.CaptureExplicitScreenAsync(context, CancellationToken.None);
                        Check(explicitFrame is not null && explicitFrame.Target == silent && explicitFrame.HasPixels &&
                            !app.ReadAutomaticScreenHistory().Any(item => item.Target == silent),
                            "An explicit request captures the disabled silent editor once while music plays, outside automatic history");
                    }
                    finally
                    {
                        if (!editor.HasExited) editor.Kill();
                        await editor.WaitForExitAsync();
                    }
                }
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                if (player is not null) { if (!player.HasExited) player.Kill(); player.Dispose(); }
                app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run();
        if (failure is not null) throw failure;
    }

    private static async Task<AutomaticScreenObservation> VerifyCapture(App app, LocalTranscriptStore store,
        List<(AutomaticScreenObservation Info, bool FixturePixels)> frames, ScreenWindowTarget target, int start)
    {
        var frame = await WaitFor(() => frames.Skip(start).FirstOrDefault(item =>
            item.Info.Target == target && item.FixturePixels).Info, "the correct live window pixels");
        Check(frame.Source.ProcessId == target.Owner.ProcessId && frame.Target.Handle == target.Handle,
            "Automatic screenshot contains the fixture pixels and matches its PID and HWND");
        Check(store.ReadRecent().Any(row => row.CaptureSessionId == frame.CaptureSessionId && row.EndUtc <= frame.CapturedAt),
            "A saved transcript for the same audio session precedes the screenshot");
        Check(app.ReadAutomaticScreenHistory().Any(item => item.FrameId == frame.FrameId),
            "The captured screenshot is retained and its session matches a local transcript");
        return frame;
    }

    private static void Set(CheckBox toggle, bool value)
    {
        toggle.IsChecked = value;
        toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static async Task<T> WaitFor<T>(Func<T?> test, string label, int seconds = 20) where T : class
    {
        var elapsed = Stopwatch.StartNew();
        do
        {
            if (test() is { } item) return item;
            await Task.Delay(140);
        } while (elapsed.Elapsed.TotalSeconds < seconds);
        throw new InvalidOperationException("Timed out waiting for " + label);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        if (node is T match) yield return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var item in Descendants<T>(VisualTreeHelper.GetChild(node, i)))
                yield return item;
    }

    private static void Check(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }
}
