using System.IO;
using System.Windows;
using System.Windows.Threading;
using Hearly.Listen;
using Microsoft.Win32;

namespace Hearly.App;

public partial class App
{
    private CapturePermissions? _capturePermissions;
    private CapturePermissions? _captureSetupDraft;
    private IReadOnlyList<InstalledCaptureApp> _installedCaptureApps = [];
    private readonly Dictionary<string, CaptureApp> _observedCaptureApps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TimeSpan> _audibleSince = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _offeredApps = new(StringComparer.OrdinalIgnoreCase);
    private CaptureAppSettingsWindow? _captureAppSettings;
    private CaptureOfferWindow? _captureOffer;
    private string? _currentOfferId;
    private string? _setupMarker;
    private bool _captureSetupComplete, _captureInventoryReady, _captureInventoryBusy, _windowsLocked, _windowsSuspended;
    private DateTimeOffset _nextCaptureInventory;
    private string? _captureInventoryError;
    private CaptureApp? _activeCaptureApp;
    private string? _activeOutputRoute;
    private bool _captureTestProfile;
    private bool ReleaseAcceptanceUi => _captureTestProfile &&
        Environment.GetEnvironmentVariable("HEARLY_TEST_RELEASE_UI") == "1";
    private string SettingsPath => _captureTestProfile
        ? Path.Combine(CaptureAcceptanceDirectory, "settings.json") : HearlySettings.SettingsFilePath;
    private HashSet<string>? _renderEndpoints;

    private static (ResolvedPlaybackSource[], HashSet<string>) ScanPlaybackApps()
    {
        var endpoints = new HashSet<string>(StringComparer.Ordinal);
        var sources = AudioSessionDiscovery.Scan(endpoint: id => endpoints.Add(id))
            .Select(source => new ResolvedPlaybackSource(source, CaptureAppInventory.Resolve(source.Source))).ToArray();
        return (sources, endpoints);
    }
    private static string CaptureAcceptanceDirectory => Path.Combine(Path.GetTempPath(), "Hearly-Capture-Policy-Acceptance");

    private bool CanCapture => _captureSetupComplete && !_autoCapturePaused && !_quitRequested
        && !_windowsLocked && !_windowsSuspended;
    private bool AllowsCapture(string? appId) => CanCapture && _capturePermissions?.Allows(appId) == true;

    private void InitializeCapturePolicy()
    {
        var path = CapturePermissions.DefaultPath;
        if (_captureTestProfile)
            path = Path.Combine(CaptureAcceptanceDirectory, "capture-permissions.json");
        _capturePermissions = new CapturePermissions(path);
        _setupMarker = Path.Combine(Path.GetDirectoryName(path)!, "capture-setup-complete");
        _captureSetupComplete = File.Exists(_setupMarker) && _capturePermissions.HasSavedChoices;
        if (!_captureSetupComplete) _captureSetupDraft = _capturePermissions.CreateSetupDraft();
        SystemEvents.SessionSwitch += OnWindowsSessionSwitch;
        SystemEvents.PowerModeChanged += OnWindowsPowerChanged;
    }

    private async Task RefreshCaptureInventoryAsync()
    {
        if (_captureInventoryBusy || _quitRequested || _capturePermissions is null) return;
        _captureInventoryBusy = true;
        try
        {
            var installed = await Task.Run(CaptureAppInventory.ScanInstalled);
            if (_quitRequested) return;
            _installedCaptureApps = installed;
            var choices = _captureSetupDraft ?? _capturePermissions;
            choices.SeedDefaults(installed.Where(row => row.EnabledByDefault).Select(row => row.App),
                out _captureInventoryError, draft: _captureSetupDraft is not null);
            _captureInventoryReady = true;
            _captureAppSettings?.Refresh();
        }
        finally
        {
            _nextCaptureInventory = DateTimeOffset.UtcNow.AddMinutes(1);
            _captureInventoryBusy = false;
        }
    }

    private async void StartCaptureOnboarding()
    {
        await RefreshCaptureInventoryAsync();
        if (!_quitRequested && !_captureSetupComplete) OpenCaptureAppSettings();
    }

    private IReadOnlyList<CaptureAppEntry> ReadCaptureAppSettings() =>
        (_captureSetupDraft ?? _capturePermissions)?
            .List(_installedCaptureApps.Select(row => row.App).Concat(_observedCaptureApps.Values)) ?? [];

    internal void OpenCaptureAppSettings()
    {
        if (_capturePermissions is null) return;
        // The app list lives in Settings > Apps on the capsule (App.AppsUi.cs); the window stays for isolated test runs.
        if (!_captureTestProfile || ReleaseAcceptanceUi) { OpenAppsPage(); return; }
        if (_captureAppSettings is not null)
        {
            _captureAppSettings.Activate();
            return;
        }
        var window = new CaptureAppSettingsWindow(!_captureSetupComplete, ReadCaptureAppSettings,
            ChangeCapturePermission, FinishCaptureSetup);
        PrepareCaptureAcceptanceWindow(window);
        _captureAppSettings = window;
        window.Closed += (_, _) => _captureAppSettings = null;
        window.Show();
    }

    private string? FinishCaptureSetup()
    {
        if (_captureSetupComplete) return null;
        if (!_captureInventoryReady) return "Hearly is still checking installed apps.";
        if (_captureInventoryError is not null) return _captureInventoryError;
        if (_captureSetupDraft is null || _capturePermissions is null) return "App permissions are unavailable.";
        if (!_capturePermissions.SaveSetup(_captureSetupDraft, out var error)) return error;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_setupMarker!)!);
            using (File.Open(_setupMarker!, FileMode.OpenOrCreate, FileAccess.Write)) { }
            _captureSetupComplete = true;
            _captureSetupDraft = null;
            PollAudioSources(null, EventArgs.Empty);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Setup could not be saved. Automatic capture remains off.";
        }
    }

    private string? ChangeCapturePermission(CaptureApp app, CapturePermission decision)
    {
        if (_captureSetupDraft is { } draft)
            return draft.Set(app, decision, out var draftError, draft: true) ? null : draftError;
        if (_capturePermissions is null) return "App permissions are unavailable.";
        if (!_capturePermissions.Set(app, decision, out var error)) return error;
        if (_activeCaptureApp?.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase) == true &&
            decision != CapturePermission.Allowed)
            InterruptAutomaticCapture();
        if (_currentOfferId?.Equals(app.Id, StringComparison.OrdinalIgnoreCase) == true &&
            decision != CapturePermission.Undecided && _captureAppSettings?.IsActive == true)
            _captureOffer?.Close();
        PollAudioSources(null, EventArgs.Empty);
        return null;
    }

    private void ObserveAudioApps(IReadOnlyList<ResolvedPlaybackSource> sources)
    {
        bool changed = false;
        var now = _playbackClock.Elapsed;
        var audible = new Dictionary<string, CaptureApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            if (source.App is not { } app) continue;
            changed |= _observedCaptureApps.TryAdd(app.Id, app);
            if (source.Detected.HasSignal) audible.TryAdd(app.Id, app);
        }
        if (changed) _captureAppSettings?.Refresh();

        foreach (var key in _audibleSince.Keys.Where(key => !audible.ContainsKey(key)).ToArray()) _audibleSince.Remove(key);
        foreach (var key in audible.Keys) _audibleSince.TryAdd(key, now);
        if (!CanCapture || _capturePermissions?.LoadError is not null || _captureOffer is not null ||
            _captureAppSettings is not null) return;

        foreach (var app in audible.Values)
        {
            if (now - _audibleSince[app.Id] < TimeSpan.FromSeconds(2) ||
                _capturePermissions?.Get(app.Id) != CapturePermission.Undecided ||
                !_offeredApps.Add(app.Id)) continue;

            // The notice grows out of the capsule (App.AppsUi.cs); the window stays for isolated test runs.
            if (!_captureTestProfile || ReleaseAcceptanceUi)
            {
                if (ShowCaptureNotice(app)) break;
                _offeredApps.Remove(app.Id);
                continue;
            }
            var window = new CaptureOfferWindow(app, decision =>
            {
                var error = ChangeCapturePermission(app, decision);
                if (error is null) _offeredApps.Remove(app.Id);
                return error;
            });
            PrepareCaptureAcceptanceWindow(window);
            _currentOfferId = app.Id;
            _captureOffer = window;
            window.Closed += (_, _) => { _captureOffer = null; _currentOfferId = null; };
            window.Show();
            break;
        }
    }

    private void PrepareCaptureAcceptanceWindow(Window window)
    {
        if (!_captureTestProfile || Environment.GetEnvironmentVariable("HEARLY_TEST_BACKGROUND_WINDOWS") != "1")
            return;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.IsHitTestVisible = false;
        window.Opacity = 0;
    }

    private void OnWindowsSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)) return;
        Dispatcher.BeginInvoke(() =>
        {
            _windowsLocked = e.Reason == SessionSwitchReason.SessionLock;
            if (_windowsLocked) { CancelScreenQuestion(); InterruptAutomaticCapture(); }
            else PollAudioSources(null, EventArgs.Empty);
        });
    }

    private void OnWindowsPowerChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is not (PowerModes.Suspend or PowerModes.Resume)) return;
        Dispatcher.BeginInvoke(() =>
        {
            _windowsSuspended = e.Mode == PowerModes.Suspend;
            if (_windowsSuspended) { CancelScreenQuestion(); InterruptAutomaticCapture(); }
            else
            {
                _automaticScreenHistory.Purge();
                PollAudioSources(null, EventArgs.Empty);
            }
        });
    }

    private void InterruptAutomaticCapture()
    {
        StopAutomaticScreenCapture();
        _captureOffer?.Close();
        _audibleSince.Clear();
        _backgroundTranscription?.Cancel();
        foreach (var monitor in _backgroundMonitors.Values) _ = monitor.InterruptAsync();
    }

    internal bool InvokeAcceptanceTrayAction(string text)
    {
        if (!_captureTestProfile || _menu is null) return false;
        var item = _menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>()
            .FirstOrDefault(menuItem => menuItem.Text == text && menuItem.Enabled);
        if (item is null) return false;
        item.PerformClick();
        return true;
    }

    private void DisposeCapturePolicy()
    {
        SystemEvents.SessionSwitch -= OnWindowsSessionSwitch;
        SystemEvents.PowerModeChanged -= OnWindowsPowerChanged;
        _captureOffer?.Close();
        _captureAppSettings?.Close();
    }
}

internal sealed record ResolvedPlaybackSource(AudioSessionDiscovery.DetectedSource Detected, CaptureApp? App);

