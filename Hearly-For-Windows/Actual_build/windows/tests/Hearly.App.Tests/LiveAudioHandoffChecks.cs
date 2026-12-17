using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using Hearly.App;
using Hearly.Listen;

internal static class LiveAudioHandoffChecks
{
    internal static void Run(string playerA, string playerB, string audio, string action)
    {
        var profile = Path.Combine(Path.GetTempPath(), "Hearly-Capture-Policy-Acceptance");
        Directory.CreateDirectory(profile);
        var policy = new CapturePermissions(Path.Combine(profile, "capture-permissions.json"));
        foreach (var installed in CaptureAppInventory.ScanInstalled().Where(item => item.EnabledByDefault))
            Check(policy.Set(installed.App, CapturePermission.Blocked, out _), "Could not disable a default in the isolated profile.");
        var appA = CaptureAppInventory.FromPath(playerA, "Handoff A");
        var appB = CaptureAppInventory.FromPath(playerB, "Handoff B");
        Check(appA.Id != appB.Id && policy.Set(appA, CapturePermission.Allowed, out _) &&
            policy.Set(appB, CapturePermission.Allowed, out _), "Could not save two separate enabled app choices.");
        File.WriteAllText(Path.Combine(profile, "capture-setup-complete"), "");

        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var frames = new List<(AutomaticScreenObservation Metadata, int Color)>();
        app.AutomaticScreenObserved += (metadata, frame) =>
        {
            int i = (frame.Width * (frame.Height / 2) + frame.Width / 2) * 4;
            var data = frame.Pixels.Span;
            frames.Add((metadata, data[i + 2] << 16 | data[i + 1] << 8 | data[i]));
        };
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            Process? first = null, second = null;
            try
            {
                await WaitFor(() => app.MainWindow as MainWindow, "Hearly host");
                var control = Path.Combine(profile, "control-a");
                first = Launch(playerA, audio, "A", control);
                var aWindow = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly handoff fixture A"), "first app window");
                var a = await WaitFor(() => frames.FirstOrDefault(x => x.Metadata.Target == aWindow && x.Color == 0x00008b).Metadata,
                    "first app's blue screenshot");
                Check(first.Id == a.Source.ProcessId, "The first screenshot must match the first process.");
                second = Launch(playerB, audio, "B", Path.Combine(profile, "control-b"));
                var bWindow = await WaitFor(() => ScreenWindowChecks.FindFixture("Hearly handoff fixture B"), "second app window");
                var ids = (A: first.Id, B: second.Id);
                var both = Stopwatch.StartNew();
                while (true)
                {
                    var signals = await Task.Run(() => AudioSessionDiscovery.Scan());
                    if (signals.Any(row => row.Source.ProcessId == ids.A && row.HasSignal) &&
                        signals.Any(row => row.Source.ProcessId == ids.B && row.HasSignal)) break;
                    if (both.Elapsed > TimeSpan.FromSeconds(12))
                        throw new InvalidOperationException("Windows did not see both playback signals simultaneously.");
                    await Task.Delay(120);
                }
                await Task.Delay(1800);
                Check(frames.All(x => x.Metadata.Source.ProcessId == ids.A),
                    "Hearly switched before the action while both apps were playing.");
                Console.WriteLine($"BOTH PLAYING | selected app A PID {ids.A}, HWND {aWindow.Handle}. Other app B PID {ids.B}, HWND {bWindow.Handle}.");

                var pending = control + ".pending";
                File.WriteAllText(pending, action);
                File.Move(pending, control);
                var stampFile = control + ".stamp";
                var stamp = await WaitFor(() =>
                    File.Exists(stampFile) && long.TryParse(File.ReadAllText(stampFile), CultureInfo.InvariantCulture, out var value)
                    ? new Stamp(value) : null, "fixture confirming playback action");
                var actionUtc = CaptureClock.FromQpcTicks(Stopwatch.GetElapsedTime(0, stamp.Value).Ticks);
                var b = await WaitFor(() => frames.FirstOrDefault(x => x.Metadata.Source.ProcessId == ids.B).Metadata,
                    "second app's first screenshot", 55);
                var match = frames.First(x => x.Metadata.FrameId == b.FrameId);
                Check(b.Target == bWindow && match.Color == 0x006400 && b.CaptureSessionId != a.CaptureSessionId,
                    "Second screenshot did not match the second window, actual green pixels and a new capture session.");
                Check(app.ReadAutomaticScreenHistory().Any(frame => frame.FrameId == b.FrameId),
                    "The new source frame was not kept in history.");
                Check(action == "close" ? first.HasExited : !first.HasExited && aWindow.IsValid(),
                    "The original window did not have the expected open or closed state.");
                var elapsed = b.CapturedAt - actionUtc;
                Check(elapsed >= TimeSpan.Zero, "The new frame must be after the stop action.");
                Console.WriteLine($"HANDOFF | {action} | {elapsed.TotalSeconds:F2} seconds to first retained B screenshot | PID {b.Source.ProcessId} | HWND {b.Target.Handle} | source session {b.CaptureSessionId:N} | green pixels verified");
                int frameIndex = frames.Count;
                await WaitFor(() => frames.Skip(frameIndex).FirstOrDefault(x => x.Metadata.Target == bWindow).Metadata,
                    "a subsequent screenshot of the second app", 7);
                Check(frames.Skip(frameIndex).All(x => x.Metadata.Target == bWindow),
                    "The next capture did not stay on the second source.");
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                foreach (var player in new[] { first, second })
                {
                    if (player is null) continue;
                    if (!player.HasExited) player.Kill();
                    player.Dispose();
                }
                app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run();
        if (failure is not null) throw failure;
    }

    private static Process Launch(string player, string audio, string name, string control)
    {
        var start = new ProcessStartInfo(player) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(audio);
        start.ArgumentList.Add(name);
        start.ArgumentList.Add(control);
        return Process.Start(start) ?? throw new InvalidOperationException("Could not start fixture " + name);
    }

    private static async Task<T> WaitFor<T>(Func<T?> poll, string label, int seconds = 22) where T : class
    {
        var elapsed = Stopwatch.StartNew();
        do
        {
            if (poll() is { } value) return value;
            await Task.Delay(100);
        } while (elapsed.Elapsed.TotalSeconds < seconds);
        throw new InvalidOperationException("Timed out waiting for " + label);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed record Stamp(long Value);
}
