using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Hearly.App;
using Hearly.Listen;

internal static class ScreenWindowChecks
{
    internal static void Run(string browser, string directory)
    {
        Directory.CreateDirectory(directory);
        var firstFile = WriteFixture(directory, "Hearly first window", false);
        var secondFile = WriteFixture(directory, "Hearly second window", true);
        using var browserProcess = Launch(browser, directory, firstFile, appMode: true);
        try
        {
            var first = WaitFor(() => FindFixture("Hearly first window"), "first browser window");
            Require(first?.IsValid() == true, "One live window has a validated handle and owner");
            var target = first!;
            var selected = ScreenWindowTarget.ResolveAutomatic(target.Owner, target.App);
            Require(selected.Status == ScreenWindowStatus.Ready && selected.Target == target,
                "Automatic selection resolves the verified source to its single browser window");

            using var slide = CaptureFixture(target);
            Require(slide is not null && ContainsColor(slide, 16, 96, 144),
                "The live Chrome frame shows the slide fixture's expected pixels");
            if (Environment.GetEnvironmentVariable("HEARLY_TEST_SCREEN_OCR") == "1")
                VerifyOcr(Path.Combine(directory, "screen-text"), "lecture", slide!);

            using var secondProcess = Launch(browser, directory, secondFile);
            var second = WaitFor(() => FindFixture("Hearly second window"), "second browser window");
            Require(second!.Handle != target.Handle, "The second browser window has its own handle");
            using var video = WaitFor(() =>
            {
                var frame = CaptureFixture(second);
                if (frame is not null && ContainsColor(frame, 98, 26, 148)) return frame;
                frame?.Dispose();
                return null;
            }, "HTML5 video pixels");
            Require(video.Target == second, "The live Chrome frame includes the synthetic video from its exact HWND");
            if (Environment.GetEnvironmentVariable("HEARLY_TEST_FRAME_CHANGES") == "1")
                CheckPresenterMotion(second, video);
            selected = ScreenWindowTarget.ResolveAutomatic(target.Owner, target.App);
            Require(selected.Status == ScreenWindowStatus.WindowAmbiguous && selected.Target is null,
                "Two same-browser windows produce window_ambiguous without a guess");
            Require(ScreenWindowTarget.FromStartupArguments([target.ToStartupArgument()]) == target,
                "A saved explicit target still resolves to the first window with a second window open");

            var hearly = new Window { ShowActivated = false, ShowInTaskbar = false };
            try
            {
                var own = new WindowInteropHelper(hearly).EnsureHandle();
                Require(ScreenWindowTarget.Read(own) is null, "Hearly's own windows cannot become screen targets");
            }
            finally { hearly.Close(); }

            PostMessage(target.Handle, 0x0010, 0, 0);
            WaitFor(() => target.IsValid() ? null : new object(), "first window closure");
            Require(ScreenWindowTarget.FromStartupArguments([target.ToStartupArgument()]) is null && second.IsValid(),
                "An explicitly selected window closing leaves the request unavailable despite another valid window");
            PostMessage(second.Handle, 0x0010, 0, 0);
        }
        finally
        {
            if (!browserProcess.WaitForExit(4000)) browserProcess.Kill(entireProcessTree: true);
        }
    }

    internal static void RunChangeChecks(string signal)
    {
        Environment.SetEnvironmentVariable("HEARLY_TEST_EDITOR_CHANGE", signal);
        var title = $"Hearly punctuation fixture {Guid.NewGuid():N}";
        using var editor = LaunchEditor(title, false);
        try
        {
            var target = WaitFor(() => FindFixture(title), "punctuation editor");
            using var capture = WindowsGraphicsWindowCapture.Open(target)
                ?? throw new InvalidOperationException("Could not open a capture session.");
            WindowFrame? Sample() => capture.CaptureAsync(CancellationToken.None).GetAwaiter().GetResult();
            using var before = Sample() ?? throw new InvalidOperationException("Missing before frame.");
            using var history = new AutomaticScreenHistory(() => DateTimeOffset.UtcNow, 64 * 1024 * 1024);
            Guid session = Guid.NewGuid();
            Require(history.Keep(Observation(before, session), before), "The frame before typing a semicolon is kept");
            for (int i = 0; i < 4; i++)
            {
                using var same = Sample();
                if (same is not null) history.Keep(Observation(same, session), same);
            }
            Require(history.Read().Count == 1, "Unchanged editor captures do not fill history");

            File.WriteAllText(signal, "");
            Thread.Sleep(350);
            using var changed = Sample() ?? throw new InvalidOperationException("Missing edit frame.");
            Require(!before.Pixels.Span.SequenceEqual(changed.Pixels.Span),
                "Windows Graphics Capture reports different pixels for the semicolon edit");
            Require(!history.Keep(Observation(changed, session), changed), "An edit is checked again for stability");
            Thread.Sleep(550);
            using var settled = Sample() ?? throw new InvalidOperationException("Missing settled edit.");
            Require(history.Keep(Observation(settled, session), settled) &&
                history.Read().Select(frame => frame.FrameId).SequenceEqual([before.Id, settled.Id]),
                "Both the real before and stable semicolon frames are in history");
            if (Environment.GetEnvironmentVariable("HEARLY_TEST_SCREEN_RETRIEVAL") == "1")
                CheckHistoricalEvidence(history, before, settled, session);
            if (Environment.GetEnvironmentVariable("HEARLY_TEST_SCREEN_OCR") == "1")
                VerifyOcr(signal + "-ocr", "hearlyScreenMarker", before, settled);
            if (Environment.GetEnvironmentVariable("HEARLY_TEST_PLUS_EDIT") == "1")
            {
                File.WriteAllText(signal + ".plus", "");
                Thread.Sleep(350);
                using var firstPlus = Sample() ?? throw new InvalidOperationException("Missing plus candidate.");
                Require(!history.Keep(Observation(firstPlus, session), firstPlus), "The plus edit is checked again for stability");
                Thread.Sleep(550);
                using var stablePlus = Sample() ?? throw new InvalidOperationException("Missing stable plus.");
                Require(history.Keep(Observation(stablePlus, session), stablePlus) && history.Read().Count == 3,
                    "The real single-character plus edit is preserved as a distinct frame");
            }
            int stableChecks = 0;
            for (int i = 0; i < 5 && stableChecks < 2; i++)
            {
                var foreground = GetForegroundWindow();
                if (!GetCursorPos(out var cursorBefore)) continue;
                using var checkedFrame = Sample();
                if (checkedFrame is not null && GetCursorPos(out var cursorAfter) &&
                    cursorAfter == cursorBefore && GetForegroundWindow() == foreground)
                    stableChecks++;
            }
            Require(stableChecks == 2, "Two live capture checks leave the pointer and foreground window unchanged");
            Require(SetWindowPos(target.Handle, 0, 0, 0, 700, 340, 0x16), "The live capture target was resized");
            WaitFor(() =>
            {
                using var next = Sample();
                return capture.IsAvailable ? null : new object();
            }, "the old capture size to be invalidated");
            using var resized = CaptureFixture(target)
                ?? throw new InvalidOperationException("Missing frame after the capture window resized.");
            Require(resized.Target == target && (resized.Width != before.Width || resized.Height != before.Height) &&
                ContainsColor(resized, 255, 250, 205),
                "Capture resumes on the same window with the new size");
            PostMessage(target.Handle, 0x0010, 0, 0);
        }
        finally
        {
            if (!editor.WaitForExit(4000)) editor.Kill();
            Environment.SetEnvironmentVariable("HEARLY_TEST_EDITOR_CHANGE", null);
        }
    }

    private static void CheckHistoricalEvidence(AutomaticScreenHistory history, WindowFrame before, WindowFrame after, Guid session)
    {
        var now = DateTimeOffset.UtcNow;
        string appId = before.Target.App.Id;
        var spoken = new TranscriptChunk(Guid.NewGuid(), after.Target.Owner, before.CapturedAt, after.CapturedAt,
            "Use a sliding window sum for this loop. I inserted a semicolon after hearlyScreenMarker.")
        { CaptureAppId = appId, CaptureSessionId = session };
        var other = spoken with { Id = Guid.NewGuid(), Text = "A graph traversal visits each node.",
            CaptureAppId = "other", CaptureSessionId = Guid.NewGuid() };
        ScreenTextRecord EditorText(WindowFrame frame, string text) => new(frame.Id, session, appId,
            frame.Target.Owner, frame.Target.Handle.ToInt64(), frame.CapturedAt, text, "en", []);
        ScreenTextRecord[] text = [EditorText(before, "const hearlyScreenMarker = 712"),
            EditorText(after, "const hearlyScreenMarker = 712;")];
        var frames = history.Read();
        ScreenEvidence Match(string question, DateTimeOffset time) => ScreenEvidenceFinder.Find(question, time,
            [spoken, other], text, frames, id => id == appId);

        var comparison = Match("Show before and after the semicolon change to hearlyScreenMarker", now);
        Require(comparison.VisualState == VisualEvidenceState.Available &&
            comparison.Frames.Select(frame => frame.Observation.FrameId).SequenceEqual([before.Id, after.Id]),
            "Historical retrieval selects the real before and after images in capture order");
        var paraphrase = Match("Explain the rolling range aggregate", now);
        Require(paraphrase.CaptureSessionId == session && paraphrase.Transcript.Single().Id == spoken.Id &&
            paraphrase.Frames.Count > 0 && paraphrase.Frames.All(frame => frame.Observation.Target == before.Target),
            "A paraphrase finds the spoken cue and only frames from its session and window");
        Require(Match("Which slide was there just now?", now).CaptureSessionId == session,
            "A time-based question selects the relevant session");
        var expired = Match("Show before and after the semicolon change to hearlyScreenMarker",
            after.CapturedAt.AddHours(24));
        Require(expired.VisualState == VisualEvidenceState.ImageExpired && expired.Frames.Count == 0 &&
            expired.ScreenText.Count == 2 && expired.Transcript.Count == 1,
            "Expired historical screenshots are reported as missing while useful text remains");
        Require(Match("What happened 25 hours ago?", now).VisualState == VisualEvidenceState.ImageExpired,
            "A relative historical time outside the image window reports expiration");
        var blocked = ScreenEvidenceFinder.Find("hearlyScreenMarker", now, [spoken], text, frames, _ => false);
        Require(blocked.Frames.Count == 0 && blocked.Transcript.Count == 0 && blocked.ScreenText.Count == 0,
            "An app disabled for automatic capture does not provide historical evidence");
        Console.WriteLine($"Evidence: {comparison.CaptureSessionId:N} / {string.Join(", ", comparison.Frames.Select(
            frame => $"{frame.Observation.FrameId:N} ({frame.Reason})"))}.");
    }

    private static void VerifyOcr(string directory, string term, params WindowFrame[] frames)
    {
        var now = DateTimeOffset.UtcNow;
        Func<DateTimeOffset> clock = () => now;
        using var history = new AutomaticScreenHistory(clock, 64 * 1024 * 1024);
        var index = new ScreenTextIndex(directory, clock);
        using var pipeline = new ScreenOcrPipeline(history, index, clock);
        var observations = frames.Select(frame => Observation(frame, Guid.NewGuid())).ToArray();
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < frames.Length; i++)
        {
            history.Keep(observations[i], frames[i]);
            pipeline.Enqueue(observations[i]);
        }
        var rows = WaitFor(() =>
        {
            var found = index.Read(term);
            return found.Count == frames.Length ? found : null;
        }, $"OCR term {term}");
        Require(rows.Select(row => row.FrameId).SequenceEqual(frames.Select(frame => frame.Id)) &&
            rows.Zip(observations).All(pair => pair.First.CaptureSessionId == pair.Second.CaptureSessionId &&
                pair.First.CapturedAt == pair.Second.CapturedAt && pair.First.AppId == pair.Second.Target.App.Id &&
                pair.First.Lines.SelectMany(line => line.Words).Any(word => word.Width > 0)),
            $"Local OCR finds '{term}' with original frame, audio session, time, and word boxes");
        Console.WriteLine($"OCR appeared in {watch.Elapsed.TotalMilliseconds:F0} ms: {string.Join(" | ", rows.Select(row => row.Text))}");
        Require(rows.All(row => !row.PunctuationVerified), "OCR punctuation is marked unverified");
        now = rows[^1].CapturedAt + ScreenTextIndex.Retention;
        Require(index.Read(term).Count == 0 && !Directory.EnumerateFiles(directory, "*.json").Any(),
            "OCR rows and their search results expire at exactly 48 hours from capture");
    }

    private static AutomaticScreenObservation Observation(WindowFrame frame, Guid session) =>
        new(frame.Id, session, frame.Target.Owner, frame.Target, frame.Width, frame.Height, frame.CapturedAt,
            ScreenCaptureReason.Periodic, TimeSpan.Zero);

    private static void CheckPresenterMotion(ScreenWindowTarget target, WindowFrame initial)
    {
        using var history = new AutomaticScreenHistory(() => DateTimeOffset.UtcNow, 64 * 1024 * 1024);
        Guid session = Guid.NewGuid();
        Require(history.Keep(Observation(initial, session), initial), "The initial slide with presenter is retained");
        int changed = 0;
        for (int i = 0; i < 12; i++)
        {
            Thread.Sleep(525);
            using var candidate = CaptureFixture(target) ?? throw new InvalidOperationException("Missing moving video frame.");
            if (!candidate.Pixels.Span.SequenceEqual(initial.Pixels.Span)) changed++;
            history.Keep(Observation(candidate, session), candidate);
        }
        Console.WriteLine($"Moving presenter: {changed} changed candidates, {history.Read().Count} retained frames.");
        Require(changed >= 8 && history.Read().Count == 1, "A moving presenter does not fill the static slide history");
    }

    internal static void RunExpiryChecks(string evidenceDirectory)
    {
        Directory.CreateDirectory(evidenceDirectory);
        using var editor = LaunchEditor("Hearly expiry fixture", false);
        try
        {
            var target = WaitFor(() => FindFixture("Hearly expiry fixture"), "expiry editor");
            using var frame = CaptureFixture(target) ?? throw new InvalidOperationException("Missing expiry fixture image.");
            var expiry = frame.CapturedAt + AutomaticScreenHistory.Lifetime;
            using var history = new AutomaticScreenHistory(() => DateTimeOffset.UtcNow, 64 * 1024 * 1024);
            var observation = Observation(frame, Guid.NewGuid());
            Require(history.Keep(observation, frame), "Stored one real screenshot for a five-minute expiry run");
            using var copy = history.Copy(frame.Id) ?? throw new InvalidOperationException("Missing historical image copy.");
            var historyBorrow = history.WithPixels(frame.Id, (bytes, _, _) => new List<ReadOnlyMemory<byte>> { bytes })![0];
            var copyBorrow = copy.Pixels;
            Require(frame.ArmExpiry(() => DateTimeOffset.UtcNow, AutomaticScreenHistory.Lifetime),
                "One-time image and historical copy share the original five-minute deadline");
            var explicitBorrow = frame.Pixels;
            PostMessage(target.Handle, 0x0010, 0, 0);
            WaitUntil(expiry.AddSeconds(-2));
            Require(history.Read().Count == 1 && copy.HasPixels && frame.HasPixels,
                "Real screenshot and copies are available two seconds before expiry");
            WaitUntil(expiry.AddMilliseconds(500));
            Require(!historyBorrow.Span.ContainsAnyExcept((byte)0) && !copyBorrow.Span.ContainsAnyExcept((byte)0) &&
                !explicitBorrow.Span.ContainsAnyExcept((byte)0),
                "Timer cleared retained, staged, and explicit pixels without a history read");
            Require(history.Read().Count == 0 && history.Copy(frame.Id) is null && !copy.HasPixels && !frame.HasPixels,
                "All screenshot access paths are unavailable after five real minutes");
            Require(!Directory.EnumerateFiles(evidenceDirectory).Any(), "The test profile contains no screenshot files");
        }
        finally
        {
            if (!editor.WaitForExit(4000)) editor.Kill();
        }
    }

    private static void WaitUntil(DateTimeOffset instant)
    {
        while (instant - DateTimeOffset.UtcNow is var delay && delay > TimeSpan.Zero)
            Thread.Sleep(delay < TimeSpan.FromSeconds(1) ? delay : TimeSpan.FromSeconds(1));
    }

    internal static void RunFrameChecks()
    {
        const string title = "Hearly capture pixel fixture";
        using var editor = LaunchEditor(title, false);
        try
        {
            var target = WaitFor(() => FindFixture(title), "capture editor");
            var startedAt = DateTimeOffset.UtcNow;
            using var first = CaptureFixture(target) ?? throw new InvalidOperationException("No initial editor frame.");
            Require(first.Target == target && first.Pixels.Length == first.Width * first.Height * 4,
                "A Windows Graphics Capture frame contains the requested HWND and expected BGRA dimensions");
            Require(first.CapturedAt >= startedAt.AddSeconds(-1) && first.CapturedAt <= DateTimeOffset.UtcNow.AddSeconds(1),
                "The frame timestamp maps to the current audio UTC clock");
            Require(ContainsColor(first, 255, 250, 205), "The live capture contains the editor fixture's expected pixel colors");
            if (Environment.GetEnvironmentVariable("HEARLY_TEST_FRAME_PREVIEW") == "1") ShowPreview(first);

            var firstWidth = first.Width;
            var firstHeight = first.Height;
            Require(SetWindowPos(target.Handle, 0, 0, 0, 700, 340, 0x16), "The fixture was resized");
            using var resized = WaitFor(() =>
            {
                var frame = CaptureFixture(target);
                if (frame is not null && (frame.Width != firstWidth || frame.Height != firstHeight)) return frame;
                frame?.Dispose();
                return null;
            }, "a resized frame");
            Require(resized.Target == target && ContainsColor(resized, 255, 250, 205), "Resizing preserves the window identity and pixels");

            ShowWindow(target.Handle, 6);
            WaitFor(() => target.IsValid() ? null : new object(), "minimized target");
            using var minimized = CaptureFixture(target);
            Require(minimized is null, "A minimized target does not return another window or stale pixels");
            ShowWindow(target.Handle, 9);
            WaitFor(() => target.IsValid() ? new object() : null, "restored target");
            using var restored = CaptureFixture(target);
            Require(restored is not null && restored.Target == target, "The same HWND can be captured again after restore");

            ScreenHistoryChecks.VerifyArchive(first);
            var borrowed = first.Pixels;
            first.Dispose();
            Require(!borrowed.Span.ContainsAnyExcept((byte)0), "Disposing a frame clears its owned pixel buffer");
            PostMessage(target.Handle, 0x0010, 0, 0);
        }
        finally
        {
            if (!editor.WaitForExit(4000)) editor.Kill();
        }
    }

    private static WindowFrame? CaptureFixture(ScreenWindowTarget target) =>
        WindowsGraphicsWindowCapture.CaptureAsync(target).GetAwaiter().GetResult();

    private static bool ContainsColor(WindowFrame frame, int red, int green, int blue)
    {
        var pixels = frame.Pixels.Span;
        for (int offset = 0; offset < pixels.Length; offset += 4)
            if (Math.Abs(pixels[offset] - blue) <= 2 && Math.Abs(pixels[offset + 1] - green) <= 2 &&
                Math.Abs(pixels[offset + 2] - red) <= 2)
                return true;
        return false;
    }

    private static void ShowPreview(WindowFrame frame)
    {
        var copy = frame.Pixels.ToArray();
        try
        {
            var app = new Application();
            var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(frame.Width, frame.Height, 96, 96,
                System.Windows.Media.PixelFormats.Bgr32, null, copy, frame.Width * 4);
            var preview = new Window
            {
                Title = "Hearly captured frame preview", Width = frame.Width, Height = frame.Height, Topmost = true,
                Content = new System.Windows.Controls.Image { Source = bitmap }
            };
            var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            timeout.Tick += (_, _) => { timeout.Stop(); preview.Close(); };
            preview.Closed += (_, _) => { timeout.Stop(); preview.Content = null; };
            timeout.Start();
            app.Run(preview);
        }
        finally { Array.Clear(copy); }
    }

    internal static void RunEditorChecks()
    {
        using var editor = LaunchEditor("Hearly silent editor fixture", false);
        try
        {
            var target = WaitFor(() => FindFixture("Hearly silent editor fixture"), "silent editor");
            Require(target.IsValid(), "A silent editor supplies a valid independent screen target");
            using var protectedEditor = LaunchEditor("Hearly protected editor fixture", true);
            try
            {
                var protectedWindow = WaitFor(() =>
                {
                    var hwnd = FindHandle("Hearly protected editor fixture");
                    return hwnd != 0 && GetWindowDisplayAffinity(hwnd, out var mode) && mode == 0x11
                        ? new FixtureWindow(hwnd) : null;
                }, "protected editor");
                Require(GetWindowDisplayAffinity(protectedWindow.Handle, out var affinity) && affinity == 0x11,
                    "The protected editor has independent Windows capture exclusion");
                Require(ScreenWindowTarget.Read(protectedWindow.Handle) is null,
                    "A window with capture exclusion is unavailable for an explicit request");
                PostMessage(protectedWindow.Handle, 0x0010, 0, 0);
            }
            finally
            {
                if (!protectedEditor.WaitForExit(4000)) protectedEditor.Kill();
            }
            PostMessage(target.Handle, 0x0010, 0, 0);
        }
        finally
        {
            if (!editor.WaitForExit(4000)) editor.Kill();
        }
    }

    internal static void RunEditorFixture(string title, bool protect)
    {
        var app = new Application();
        var editor = new Window
        {
            Title = title, Width = 560, Height = 280, ShowActivated = false,
            Content = new System.Windows.Controls.TextBox
            {
                Text = "const hearlyScreenMarker = 712;", FontSize = 26,
                Background = System.Windows.Media.Brushes.LemonChiffon
            }
        };
        if (Environment.GetEnvironmentVariable("HEARLY_TEST_EDITOR_CHANGE") is { } signal &&
            editor.Content is System.Windows.Controls.TextBox text)
        {
            text.Text = "const hearlyScreenMarker = 712";
            text.IsReadOnly = true;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            bool insertedSemicolon = false;
            timer.Tick += (_, _) =>
            {
                if (!insertedSemicolon && File.Exists(signal))
                {
                    insertedSemicolon = true;
                    text.AppendText(";");
                    if (Environment.GetEnvironmentVariable("HEARLY_TEST_PLUS_EDIT") != "1") timer.Stop();
                }
                else if (insertedSemicolon && File.Exists(signal + ".plus"))
                {
                    timer.Stop();
                    text.Text = text.Text.Insert(text.Text.Length - 1, "+");
                }
            };
            timer.Start();
        }
        app.Run(WithProtection(editor, protect));
    }

    private static Window WithProtection(Window window, bool protect)
    {
        if (!protect) return window;
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Loaded += (_, _) =>
        {
            if (!SetWindowDisplayAffinity(new WindowInteropHelper(window).Handle, 0x11))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        };
        return window;
    }

    internal static Process LaunchEditor(string title, bool protect)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(ScreenWindowChecks).Assembly.Location);
        start.ArgumentList.Add("--screen-editor-fixture");
        start.ArgumentList.Add(title);
        start.ArgumentList.Add(protect.ToString());
        return Process.Start(start) ?? throw new InvalidOperationException("Could not start the editor fixture.");
    }

    private sealed record FixtureWindow(nint Handle);

    private static string WriteFixture(string directory, string title, bool video)
    {
        var path = Path.Combine(directory, title + ".html");
        const string slideBody = "<body style='background:#106090;color:white'><h1>Sliding window lecture fixture</h1>";
        const string videoBody = """
            <body style="background:#106090;color:white;display:flex;align-items:start;gap:30px">
            <h1 style="flex:1">Sliding window lecture fixture</h1>
            <video autoplay muted playsinline width="410" height="230"></video>
            <script>
            const canvas = document.createElement('canvas');
            canvas.width = 560;
            canvas.height = 320;
            const paint = canvas.getContext('2d');
            document.querySelector('video').srcObject = canvas.captureStream(10);
            let tick = 0;
            setInterval(() => {
              paint.fillStyle = '#621a94';
              paint.fillRect(0, 0, 560, 320);
              paint.fillStyle = 'white';
              const x = 230 + Math.sin(tick / 3) * 120;
              const y = 120 + Math.cos(tick++ / 5) * 35;
              paint.beginPath();
              paint.ellipse(x, y, 60, 75, 0, 0, Math.PI * 2);
              paint.fill();
            }, 100);
            </script>
            """;
        File.WriteAllText(path, $"<!doctype html><meta charset=utf-8><title>{title}</title>" +
            (video ? videoBody : slideBody));
        return path;
    }

    private static Process Launch(string browser, string directory, string fixture, bool appMode = false)
    {
        var start = new ProcessStartInfo(browser) { UseShellExecute = false };
        start.ArgumentList.Add("--user-data-dir=" + Path.Combine(directory, "browser-profile"));
        start.ArgumentList.Add("--no-first-run");
        start.ArgumentList.Add("--no-default-browser-check");
        start.ArgumentList.Add("--disable-background-networking");
        start.ArgumentList.Add("--disable-extensions");
        var uri = new Uri(fixture).AbsoluteUri;
        if (appMode) start.ArgumentList.Add("--app=" + uri);
        else
        {
            start.ArgumentList.Add("--new-window");
            start.ArgumentList.Add(uri);
        }
        return Process.Start(start) ?? throw new InvalidOperationException("Could not open the fixture browser.");
    }

    internal static ScreenWindowTarget? FindFixture(string title) => ScreenWindowTarget.Read(FindHandle(title));

    private static nint FindHandle(string title)
    {
        nint result = 0;
        EnumWindows((window, _) =>
        {
            var text = new StringBuilder(512);
            if (GetWindowText(window, text, text.Capacity) > 0 && text.ToString().StartsWith(title, StringComparison.Ordinal))
            {
                result = window;
                return false;
            }
            return true;
        }, 0);
        return result;
    }

    private static T WaitFor<T>(Func<T?> find, string label) where T : class
    {
        var timer = Stopwatch.StartNew();
        do
        {
            if (find() is { } result) return result;
            Thread.Sleep(100);
        } while (timer.Elapsed < TimeSpan.FromSeconds(15));
        throw new InvalidOperationException("Timed out waiting for " + label);
    }

    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);
    private delegate bool WindowCallback(nint window, nint state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}
