using System.IO;
using Hearly.App;

internal static class CapturePermissionChecks
{
    internal static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("HearlyCapturePermissions-");
        try
        {
            var path = Path.Combine(directory.FullName, "capture-permissions.json");
            var clock = new TestClock();
            var chrome = new CaptureApp("exe:C:/Apps/Chrome/chrome.exe", "Chrome");
            var teams = new CaptureApp("package:MSTeams_8wekyb3d8bbwe", "Teams");
            var editor = new CaptureApp("exe:C:/Apps/Code/Code.exe", "Code");
            var impostor = new CaptureApp("exe:C:/Temp/chrome.exe", "Chrome");
            var policy = new CapturePermissions(path, clock);

            Check(!policy.Allows(chrome.Id) && !policy.Allows(null), "Missing choices and unknown apps are undecided");
            Check(policy.SeedDefaults([chrome, teams], out _) && policy.Allows(chrome.Id) && policy.Allows(teams.Id)
                && !policy.Allows(editor.Id) && !policy.Allows(impostor.Id), "Only verified defaults supplied by inventory are enabled");
            Check(policy.List([editor, chrome, teams, chrome]).Select(row => row.App.Id)
                .SequenceEqual([chrome.Id, teams.Id, editor.Id]), "Detected app list removes duplicates and shows enabled apps first");

            Check(policy.Set(teams, CapturePermission.Blocked, out _) &&
                policy.Set(chrome, CapturePermission.Snoozed, out _), "Block and snooze choices save locally");
            var restarted = new CapturePermissions(path, clock);
            Check(restarted.SeedDefaults([chrome, teams], out _) && !restarted.Allows(chrome.Id)
                && restarted.Get(teams.Id) == CapturePermission.Blocked, "Default refresh and restart preserve saved choices");
            Check(restarted.List([editor]).Count == 3, "Settings retains choices for apps that are not currently detected");
            clock.UtcNow += TimeSpan.FromDays(10) - TimeSpan.FromTicks(1);
            Check(restarted.Get(chrome.Id) == CapturePermission.Snoozed, "Snooze is active one tick before ten days");
            clock.UtcNow += TimeSpan.FromTicks(1);
            Check(restarted.Get(chrome.Id) == CapturePermission.Undecided &&
                restarted.Get(teams.Id) == CapturePermission.Blocked, "Snooze expires exactly at ten days and block persists");
            Check(restarted.SeedDefaults([chrome], out _) && !restarted.Allows(chrome.Id),
                "Expired snooze can prompt again without becoming a default grant");
            Check(restarted.Set(editor, CapturePermission.Allowed, out _) &&
                new CapturePermissions(path, clock).Allows(editor.Id.ToUpperInvariant()), "Explicit allow survives restart across path casing");

            var firstRunPath = Path.Combine(directory.FullName, "first-run.json");
            var firstRun = new CapturePermissions(firstRunPath, clock);
            var draft = firstRun.CreateSetupDraft();
            Check(draft.SeedDefaults([chrome, teams], out _, draft: true) &&
                draft.List([editor]).Count(entry => entry.Permission == CapturePermission.Allowed) == 2 &&
                !File.Exists(firstRunPath) && !firstRun.Allows(chrome.Id),
                "Setup shows detected defaults before authorizing or saving capture");
            Check(draft.Set(chrome, CapturePermission.Blocked, out _, draft: true) &&
                draft.Set(editor, CapturePermission.Allowed, out _, draft: true) &&
                firstRun.SaveSetup(draft, out _), "Finish setup saves the reviewed selection");
            var reviewed = new CapturePermissions(firstRunPath, clock);
            Check(reviewed.HasSavedChoices && reviewed.Get(chrome.Id) == CapturePermission.Blocked &&
                reviewed.Allows(teams.Id) && reviewed.Allows(editor.Id), "Reviewed app choices survive restart");
            Check(!new CapturePermissions(Path.Combine(directory.FullName, "missing.json")).HasSavedChoices,
                "Missing choices cannot mark setup complete");
            var emptyPath = Path.Combine(directory.FullName, "empty.json");
            var empty = new CapturePermissions(emptyPath);
            Check(empty.SaveSetup(empty.CreateSetupDraft(), out _) &&
                new CapturePermissions(emptyPath).HasSavedChoices, "Setup with no eligible apps survives restart");

            File.WriteAllText(path, "{broken json");
            var unreadable = new CapturePermissions(path, clock);
            Check(unreadable.LoadError is not null && !unreadable.SeedDefaults([chrome], out _)
                && !unreadable.Allows(chrome.Id) && File.ReadAllText(path) == "{broken json",
                "Unreadable permission data stays closed and is preserved");
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException($"FAIL: {message}");
        Console.WriteLine($"PASS: {message}");
    }

    private sealed class TestClock : TimeProvider
    {
        internal DateTimeOffset UtcNow = new(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}

