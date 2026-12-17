using System.IO;
using Hearly.App;
using Hearly.Listen;

internal static class ScreenHistoryChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
        using var history = new AutomaticScreenHistory(() => now, 64);
        var owner = new AudioSource(20, now.UtcDateTime, "Fixture");
        var target = new ScreenWindowTarget(1, owner, 1, "Example", new CaptureApp("example", "Fixture"));
        var session = Guid.NewGuid();
        AutomaticScreenObservation Observe(WindowFrame frame) => new(frame.Id, session, owner, target,
            frame.Width, frame.Height, frame.CapturedAt, default, TimeSpan.Zero);
        using var original = new WindowFrame(target, 4, 1, now, new byte[16]);
        Require(history.Keep(Observe(original), original), "Initial automatic screenshot is kept");
        using var duplicate = new WindowFrame(target, 4, 1, now, original.Pixels.ToArray());
        Require(!history.Keep(Observe(duplicate), duplicate), "Identical automatic screenshot is deduplicated");
        byte[] edit = [75, 75, 75, 0, 0, 0, 0, 0, 75, 75, 75, 0, 75, 75, 75, 0];
        using var provisional = new WindowFrame(target, 4, 1, now, edit.ToArray());
        Require(!history.Keep(Observe(provisional), provisional), "A new change waits for stability");
        using var changed = new WindowFrame(target, 4, 1, now.AddMilliseconds(500), edit);
        Require(history.Keep(Observe(changed), changed), "A persistent small change is retained");
        using var oversize = new WindowFrame(target, 24, 1, now, new byte[96]);
        Require(!history.Keep(Observe(oversize), oversize), "An oversized screenshot is not retained");
        using var next = new WindowFrame(target, 10, 1, now.AddMilliseconds(500), new byte[40]);
        Require(history.Keep(Observe(next), next) &&
            history.Read().Select(frame => frame.FrameId).SequenceEqual([changed.Id, next.Id]),
            "Automatic frame history evicts old pixels at its byte limit");
        now += TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(500) - TimeSpan.FromTicks(1);
        Require(history.Read().Count == 2, "Screenshots remain available immediately before five minutes");
        now += TimeSpan.FromTicks(1);
        Require(history.Read().Count == 0 && !history.Keep(Observe(original), original),
            "Screenshots expire at five minutes and an expired frame cannot return");
        VerifyArchive(original);
        VerifyLowSpace(original, Observe(original));
        VerifyReducedArchive(target, session, original.CapturedAt);

        now = original.CapturedAt;
        using var staged = new AutomaticScreenHistory(() => now, 64);
        var observation = Observe(original);
        Require(staged.Keep(observation, original, awaitingTranscript: true) &&
            staged.Read().Count == 0 && staged.Copy(original.Id) is null,
            "Unconfirmed lecture screenshots are hidden from history and retrieval");
        Require(staged.Confirm([new(Guid.NewGuid(), now.AddSeconds(-1), now.AddSeconds(1))], default).Count == 0 &&
            staged.Confirm([new(session, now.AddSeconds(1), now.AddSeconds(2))], default).Count == 0,
            "A different audio session or transcript time cannot publish an image");
        Require(staged.Confirm([new(session, now.AddSeconds(-1), now.AddSeconds(1))], default).Single() == observation &&
            staged.Read().Single() == observation, "Matching transcript coverage publishes the staged image");
        using var unrelated = new WindowFrame(target, 8, 1, now, new byte[32]);
        Require(staged.Keep(Observe(unrelated), unrelated, awaitingTranscript: true),
            "A later unconfirmed image is temporarily buffered");
        now = now.AddSeconds(45);
        Require(staged.Confirm([new(session, original.CapturedAt, now)], default).Count == 0 &&
            staged.Read().Single() == observation, "Unconfirmed screenshots expire after 45 seconds");
    }

    private static void VerifyLowSpace(WindowFrame frame, AutomaticScreenObservation info)
    {
        var directory = Directory.CreateTempSubdirectory("hearly-low-space-");
        try
        {
            long free = 511L * 1024 * 1024;
            var archive = new ScreenFrameArchive(directory.FullName, 256L * 1024 * 1024,
                DateTimeOffset.MinValue, () => free);
            Require(!archive.Save(info, frame.Pixels.Span) && archive.IsLowOnSpace &&
                !directory.EnumerateFiles().Any(), "Low disk space prevents new screenshot writes");
            free = 513L * 1024 * 1024;
            Require(archive.Save(info, frame.Pixels.Span) && !archive.IsLowOnSpace,
                "Screenshot writes resume when free disk space recovers");
            var reopened = new ScreenFrameArchive(directory.FullName, 256L * 1024 * 1024,
                info.CapturedAt.AddHours(24) - AutomaticScreenHistory.ArchiveRetention, () => free);
            Require(reopened.Count == 0 && !directory.EnumerateFiles().Any(),
                "Startup deletes screenshots from the earlier build at the new 24-hour cutoff");
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void VerifyReducedArchive(ScreenWindowTarget target, Guid session, DateTimeOffset captured)
    {
        byte[] pixels = new byte[1000 * 500 * 4];
        new Random(42).NextBytes(pixels);
        using var original = new WindowFrame(target, 1000, 500, captured, pixels);
        var info = new AutomaticScreenObservation(original.Id, session, target.Owner, target,
            original.Width, original.Height, captured, default, TimeSpan.Zero);
        var now = captured;
        var directory = Directory.CreateTempSubdirectory("hearly-reduced-archive-");
        try
        {
            using (var history = new AutomaticScreenHistory(() => now, 8 * 1024 * 1024))
            {
                history.EnableArchive(directory.FullName);
                Require(history.Keep(info, original) && history.SizeOf(original.Id) is < 1_500_000,
                    "A large screenshot takes less space after archive resizing");
                Require(history.WithPixels(original.Id, (source, width, height) =>
                    width == 1000 && height == 500 && source.Span.SequenceEqual(pixels) ? "full" : "different") == "full",
                    "Live OCR gets original dimensions and pixels");
                using var same = new WindowFrame(target, 1000, 500, now, pixels.ToArray());
                Require(!history.Keep(info with { FrameId = same.Id }, same), "Live duplicates still use the original baseline");
                now = now.AddMinutes(6);
                using var later = new WindowFrame(target, 1000, 500, now, pixels.ToArray());
                Require(!history.Keep(info with { FrameId = later.Id, CapturedAt = now }, later),
                    "An unchanged frame stays deduplicated against the resized baseline after RAM expiry");
            }
            using var reopened = new AutomaticScreenHistory(() => now, 8 * 1024 * 1024);
            reopened.EnableArchive(directory.FullName);
            using var archived = reopened.Copy(original.Id);
            Require(reopened.Read().Single() == info && archived is { Width: 850, Height: 425 } &&
                archived.Pixels.Length == 850 * 425 * 4,
                "Reopened large screenshot supplies its smaller dimensions with the original frame ID and timestamp");
        }
        finally { directory.Delete(recursive: true); }
    }

    internal static void VerifyArchive(WindowFrame original)
    {
        var temporary = Directory.CreateTempSubdirectory("hearly-archive-");
        try
        {
            var captured = original.CapturedAt;
            var now = captured;
            var info = new AutomaticScreenObservation(original.Id, Guid.NewGuid(), original.Target.Owner,
                original.Target, original.Width, original.Height, captured, ScreenCaptureReason.SourceStart, TimeSpan.Zero);
            var text = new ScreenTextIndex(Path.Combine(temporary.FullName, "ocr"), () => now);
            var images = Path.Combine(temporary.FullName, "images");
            using (var history = new AutomaticScreenHistory(() => now, 64 * 1024 * 1024))
            {
                history.EnableArchive(images);
                Require(history.Keep(info, original), "Wrote a screenshot to the archive");
                using var duplicate = new WindowFrame(original.Target, original.Width, original.Height, captured,
                    original.Pixels.ToArray());
                Require(!history.Keep(info with { FrameId = duplicate.Id }, duplicate) &&
                    Directory.GetFiles(images, "*.frame").Length == 1, "Duplicate pixels did not create an archive file");
                now = captured.AddMinutes(6);
                using var laterDuplicate = new WindowFrame(original.Target, original.Width, original.Height, now,
                    original.Pixels.ToArray());
                Require(!history.Keep(info with { FrameId = laterDuplicate.Id, CapturedAt = now }, laterDuplicate) &&
                    Directory.GetFiles(images, "*.frame").Length == 1, "An unchanged slide remains deduplicated after RAM expiry");
                text.Save(new(original.Id, info.CaptureSessionId, original.Target.App.Id, info.Source,
                    original.Target.Handle.ToInt64(), captured, "testMarker712", "en", []));
            }

            var size = new FileInfo(Directory.GetFiles(images, "*.frame").Single()).Length;
            now = captured.AddHours(23);
            using (var reopened = new AutomaticScreenHistory(() => now, 64 * 1024 * 1024))
            {
                reopened.EnableArchive(images);
                Require(reopened.Read().Single() == info && text.Read("testMarker712").Single().FrameId == original.Id,
                    "Screenshot metadata and OCR survived reopening at 23 hours");
                using (var retrieved = reopened.Copy(original.Id))
                    Require(retrieved is not null && retrieved.Pixels.Span.SequenceEqual(original.Pixels.Span),
                        "Reopened the exact original screenshot pixels after 23 hours");

                var evidence = ScreenEvidenceFinder.Find("What was on the screen 23 hours ago?", now,
                    [], text.Read(), reopened.Read(), _ => true);
                Require(evidence.Frames.Single().Observation.FrameId == original.Id,
                    "An hours-ago question found the exact archived screenshot");
                now = captured.AddHours(24).AddTicks(-1);
                Require(reopened.Read().Count == 1 && text.Read().Count == 1,
                    "Images and OCR are searchable one tick before the 24-hour image deadline");
                now = captured.AddHours(24);
                Require(reopened.Copy(original.Id) is null && text.Read().Count == 1 &&
                    !Directory.EnumerateFiles(images).Any(), "Image expires at 24 hours while OCR remains searchable");
                now = captured.AddHours(48);
                Require(text.Read().Count == 0, "OCR expires at 48 hours");
            }
            now = captured;
            using var capped = new AutomaticScreenHistory(() => now, 64 * 1024 * 1024);
            capped.EnableArchive(images, size + 32);
            Require(capped.Keep(info, original), "Stored the older frame in the capped archive");
            using var next = new WindowFrame(original.Target, original.Width, original.Height, captured.AddSeconds(1),
                original.Pixels.ToArray());
            now = next.CapturedAt;
            var newest = info with { FrameId = next.Id, CapturedAt = now, CaptureSessionId = Guid.NewGuid() };
            using var oneTime = new WindowFrame(original.Target, original.Width, original.Height, now,
                original.Pixels.ToArray());
            Require(capped.Keep(newest, next) && capped.Copy(original.Id) is null &&
                capped.Read().Single().FrameId == next.Id && Directory.GetFiles(images, "*.frame").Length == 1 &&
                capped.Copy(oneTime.Id) is null, "The archive evicts oldest images and keeps request-only images out");
        }
        finally { temporary.Delete(recursive: true); }
    }

    private static void Require(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException($"FAIL: {label}");
        Console.WriteLine($"PASS: {label}");
    }
}

