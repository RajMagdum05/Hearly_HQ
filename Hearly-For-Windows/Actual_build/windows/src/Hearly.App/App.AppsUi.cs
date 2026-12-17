using System.Windows;
using Hearly.SettingsUi;

namespace Hearly.App;

// Settings > Apps and the "is playing audio" notice, both on the capsule's own morphing surface. They read and change
// the existing capture choices (App.CapturePermissions.cs) and do not touch how capture itself works.
public partial class App
{
    private SettingsView? _settingsView;
    private CaptureNotice? _captureNotice;
    private Task<IReadOnlyList<UserApp>>? _userAppsLoad;

    private void EnsureUserApps()
    {
        if (_userAppsLoad is { IsCompleted: false }) return;
        _userAppsLoad = UserApps.LoadAsync();
    }

    /// <summary>Called by OpenSettings for each new settings view: gives it the Apps page.</summary>
    private void AttachAppsPage(SettingsView view)
    {
        // Settings replaces a notice that is on screen.
        if (_captureNotice is { } notice) { notice.Stop(); _captureNotice = null; _currentOfferId = null; }
        _settingsView = view;
        EnsureUserApps();
        view.SetAppsContent(new CaptureAppsPage(ReadAppRows, SetAppCapture, FinishCaptureSetup));
    }

    /// <summary>Opens Settings on the Apps page (tray "Which apps Hearly should hear", the Privacy page button and
    /// first-run setup all come here).</summary>
    private void OpenAppsPage()
    {
        if (_panel is null) return;
        CloseCaptureNotice();
        if (_settingsView is null || _panel.SettingsPageContent != _settingsView) OpenSettings();
        _settingsView?.Navigate(SettingsPage.Apps);
    }

    private (IReadOnlyList<CaptureAppsPage.Row>, bool, bool) ReadAppRows()
    {
        var installed = UserApps.Cached;
        // Start menu apps the person has never opened stay out of the default view (search still finds them).
        // With no launch record at all (Windows tracking turned off), every app counts as used.
        bool anyUsed = installed.Any(a => a.Used);
        var used = installed.ToDictionary(a => a.App.Id, a => a.Used || !anyUsed, StringComparer.OrdinalIgnoreCase);
        var shown = new Dictionary<string, CaptureApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in installed) shown.TryAdd(app.App.Id, app.App);
        // Apps seen playing audio that the Start menu does not list (still real apps, never Windows components).
        foreach (var app in _observedCaptureApps.Values)
            if (UserApps.IsUserApp(app)) shown.TryAdd(app.Id, app);

        var choices = (_captureSetupDraft ?? _capturePermissions)?.List(shown.Values) ?? [];
        var rows = choices
            .Where(entry => shown.ContainsKey(entry.App.Id) || entry.Permission != CapturePermission.Undecided)
            .Select(entry => new CaptureAppsPage.Row(
                entry with { App = shown.TryGetValue(entry.App.Id, out var named) ? named : entry.App },
                _audibleSince.ContainsKey(entry.App.Id),
                entry.Permission != CapturePermission.Undecided || _observedCaptureApps.ContainsKey(entry.App.Id) ||
                    !used.TryGetValue(entry.App.Id, out var opened) || opened))
            .OrderByDescending(row => row.Entry.Permission == CapturePermission.Allowed)
            .ThenBy(row => row.Entry.App.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        bool loading = _userAppsLoad is { IsCompleted: false } || !_captureInventoryReady;
        return (rows, !_captureSetupComplete, loading);
    }

    private string? SetAppCapture(CaptureApp app, bool capture) =>
        ChangeCapturePermission(app, capture ? CapturePermission.Allowed : CapturePermission.Blocked);

    /// <summary>
    /// Shows the notice for an app that started playing audio and is not captured. Returns false when it cannot be
    /// shown right now (the user is busy with Hearly), so it can be offered again later.
    /// </summary>
    private bool ShowCaptureNotice(CaptureApp app)
    {
        if (_panel is null || _captureNotice is not null) return false;
        if (!UserApps.IsUserApp(app)) return true; // a Windows component: never ask, and don't ask again
        if (_panel.SettingsPageOpen || _panel.IsExpanded || _capture is not null || _transcriptionRequest is not null)
            return false;

        var named = UserApps.Cached.FirstOrDefault(a => a.App.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase))?.App ?? app;
        var notice = new CaptureNotice(named, decision =>
        {
            var error = ChangeCapturePermission(app, decision);
            if (error is null)
            {
                _offeredApps.Remove(app.Id);
                CloseCaptureNotice();
            }
            return error;
        });
        notice.TimedOut += CloseCaptureNotice;
        _captureNotice = notice;
        _currentOfferId = app.Id;
        _visibility?.Wake();
        _panel.ShowSettingsPage(notice, activate: false);
        return true;
    }

    private void CloseCaptureNotice()
    {
        if (_captureNotice is not { } notice) return;
        notice.Stop();
        _captureNotice = null;
        _currentOfferId = null;
        // Back to the capsule (not to the panel), the way the notice came.
        if (_panel?.SettingsPageContent == notice) _panel.SetExpanded(false);
    }
}
