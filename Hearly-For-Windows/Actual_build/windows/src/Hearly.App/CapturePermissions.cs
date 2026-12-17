using System.IO;
using System.Text.Json;

namespace Hearly.App;

internal enum CapturePermission { Undecided, Allowed, Snoozed, Blocked }

internal sealed record CaptureApp(string Id, string DisplayName);
internal sealed record CaptureAppEntry(CaptureApp App, CapturePermission Permission, DateTimeOffset? SnoozedUntil);
internal sealed record SavedCapturePermission(CaptureApp App, CapturePermission Permission, DateTimeOffset? SnoozedUntil);

/// <summary>Local app choices, independent of appearance settings and the old global capture toggle.</summary>
internal sealed class CapturePermissions
{
    private static readonly TimeSpan SnoozeDuration = TimeSpan.FromDays(10);
    private readonly string _path;
    private readonly TimeProvider _clock;
    private Dictionary<string, SavedCapturePermission> _choices = new(StringComparer.OrdinalIgnoreCase);

    internal string? LoadError { get; }
    internal bool HasSavedChoices { get; private set; }

    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hearly", "capture-permissions.json");

    internal CapturePermissions(string path, TimeProvider? clock = null)
    {
        _path = path;
        _clock = clock ?? TimeProvider.System;
        try
        {
            // Attempt the read directly so an inaccessible file is distinguishable from a new install.
            var choices = JsonSerializer.Deserialize<SavedCapturePermission[]>(File.ReadAllText(path))
                ?? throw new JsonException("Missing capture choices.");
            var loaded = new Dictionary<string, SavedCapturePermission>(StringComparer.OrdinalIgnoreCase);
            foreach (var choice in choices)
            {
                if (choice is null || !ValidApp(choice.App) ||
                    choice.Permission is not (CapturePermission.Allowed or CapturePermission.Blocked or CapturePermission.Snoozed) ||
                    (choice.Permission == CapturePermission.Snoozed) != choice.SnoozedUntil.HasValue ||
                    !loaded.TryAdd(choice.App.Id, choice))
                    throw new JsonException("Invalid or duplicate capture choice.");
            }
            _choices = loaded;
            HasSavedChoices = true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LoadError = "App permissions could not be read. Automatic capture is off.";
        }
    }

    private CapturePermissions(CapturePermissions saved)
    {
        _path = saved._path;
        _clock = saved._clock;
        LoadError = saved.LoadError;
        _choices = new(saved._choices, StringComparer.OrdinalIgnoreCase);
    }

    internal CapturePermissions CreateSetupDraft() => new(this);

    internal bool SaveSetup(CapturePermissions draft, out string? error) =>
        Save(new(draft._choices, StringComparer.OrdinalIgnoreCase), out error);

    internal CapturePermission Get(string? appId) =>
        appId is not null && _choices.TryGetValue(appId, out var choice)
            ? EffectivePermission(choice, _clock.GetUtcNow())
            : CapturePermission.Undecided;

    internal bool Allows(string? appId) => Get(appId) == CapturePermission.Allowed;

    internal bool SeedDefaults(IEnumerable<CaptureApp> verifiedInstalledDefaults, out string? error, bool draft = false)
    {
        if (LoadError is not null) { error = LoadError; return false; }
        var next = new Dictionary<string, SavedCapturePermission>(_choices, StringComparer.OrdinalIgnoreCase);
        foreach (var app in verifiedInstalledDefaults)
            if (ValidApp(app))
                next.TryAdd(app.Id, new(app, CapturePermission.Allowed, null));

        if (next.Count != _choices.Count) return Apply(next, draft, out error);
        error = null;
        return true;
    }

    internal bool Set(CaptureApp app, CapturePermission decision, out string? error, bool draft = false)
    {
        if (!ValidApp(app)) throw new ArgumentException("A verified app identity is required.", nameof(app));
        if (decision is not (CapturePermission.Allowed or CapturePermission.Blocked or CapturePermission.Snoozed))
            throw new ArgumentOutOfRangeException(nameof(decision));
        if (LoadError is not null) { error = LoadError; return false; }

        DateTimeOffset? until = decision == CapturePermission.Snoozed
            ? _clock.GetUtcNow() + SnoozeDuration : null;
        var next = new Dictionary<string, SavedCapturePermission>(_choices, StringComparer.OrdinalIgnoreCase)
        {
            [app.Id] = new(app, decision, until)
        };
        return Apply(next, draft, out error);
    }

    internal IReadOnlyList<CaptureAppEntry> List(IEnumerable<CaptureApp> detected)
    {
        var now = _clock.GetUtcNow();
        return detected.Concat(_choices.Values.Select(choice => choice.App))
            .Where(ValidApp)
            .DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase)
            .Select(app =>
            {
                if (!_choices.TryGetValue(app.Id, out var choice))
                    return new CaptureAppEntry(app, CapturePermission.Undecided, null);
                var permission = EffectivePermission(choice, now);
                return new CaptureAppEntry(app, permission,
                    permission == CapturePermission.Snoozed ? choice.SnoozedUntil : null);
            })
            .OrderByDescending(entry => entry.Permission == CapturePermission.Allowed)
            .ThenBy(entry => entry.App.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(entry => entry.App.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static CapturePermission EffectivePermission(SavedCapturePermission choice, DateTimeOffset now) =>
        choice.Permission == CapturePermission.Snoozed && choice.SnoozedUntil <= now
            ? CapturePermission.Undecided : choice.Permission;

    private static bool ValidApp(CaptureApp? app) =>
        app is not null && !string.IsNullOrWhiteSpace(app.Id) && !string.IsNullOrWhiteSpace(app.DisplayName);

    private bool Apply(Dictionary<string, SavedCapturePermission> choices, bool draft, out string? error)
    {
        if (!draft) return Save(choices, out error);
        _choices = choices;
        error = null;
        return true;
    }

    private bool Save(Dictionary<string, SavedCapturePermission> choices, out string? error)
    {
        if (LoadError is not null) { error = LoadError; return false; }
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(choices.Values));
            File.Move(temporary, _path, overwrite: true);
            _choices = choices;
            HasSavedChoices = true;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "App permissions could not be saved.";
            return false;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

