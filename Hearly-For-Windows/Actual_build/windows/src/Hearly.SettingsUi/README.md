# Hearly.SettingsUi

Hearly's full settings window as a reusable WPF component (.NET 10, `net10.0-windows`).
Sidebar pages: **General, Shortcuts, Audio, Privacy, About**. Graphite/lime identity and the Signal H mark
from `docs/design/HEARLY_DESIGN_SPEC.md`. No package dependencies, no persistence, no microphone, no network.

It is not in `Hearly.sln` and nothing in `Hearly.App` references it yet. The host integrates it later.

## Public contract

| Type | Purpose |
|---|---|
| `HearlyPreferences(bool ExpandOnHover, bool OpenPanelOnLaunch, bool EnableAnimations)` | Immutable values in and out. Same names and defaults as `Hearly.App.HearlySettings`. |
| `SettingsView` (UserControl) | The whole surface. Embed anywhere. |
| `HearlySettingsWindow` (Window) | Borderless, resizable, draggable window around the view. Closes on save or cancel. |
| `event Saved (PreferencesSavedEventArgs)` | Full edited set in `e.Preferences`. Persist here. If that fails, call `e.Reject("message")`: edits stay, the message shows in red, the window stays open. |
| `event Canceled` | Cancel button, close button, Esc, or (window) Alt+F4 / any other close. The draft is discarded. Raised at most once per window. |
| `SettingsEnvironment` (optional) | `AppVersion` for About; `SystemAnimationsEnabled` (defaults to the live Windows value); `OpenSystemSettings` (defaults to the shell, for the two `ms-settings:` buttons). |
| `SettingsPage` | Open on a page: `new HearlySettingsWindow(prefs, env, SettingsPage.Privacy)`, or `view.Navigate(...)`. |
| `view.ShowNotice(message, isError)` | Footer message, for example the host's "Settings could not be read. Defaults are in use." |

Save is enabled only when something changed. Keyboard: arrows / Home / End in the sidebar, Tab through controls,
Space toggles, **Ctrl+S** save, **Esc** cancel, **Ctrl+Tab / Ctrl+Shift+Tab** or **Ctrl+PageDown / PageUp** cycle pages,
**Ctrl+1…5** jump. Below 700 DIP wide the sidebar collapses to icons; minimum window 560 × 460; pages scroll, footer stays.
Page transitions use `spring.smooth` and fall back to a 120 ms fade when either the animations preference or Windows
animation effects are off.

What is truthful on each page:
- **General**: the three real preferences.
- **Shortcuts**: Alt+X tap / hold / double tap and Esc, per `APP_FOUNDATION_CONTRACT.md`. Rebinding is marked *Not available yet*.
- **Audio**: Windows default input device (button opens `ms-settings:sound`), the 60 s question limit. Device picker,
  microphone test and voice replies are disabled and marked *Not available yet*.
- **Privacy**: what is captured (question audio in memory only, foreground app and window title, amber = recording);
  button opens `ms-settings:privacy-microphone`. Screen context and history are marked *Not available yet*.
- **About**: host-supplied version (or "Development build"), build status, MIT acknowledgement.

## Integration (later, by the host owner)

1. Add a project reference from `Hearly.App` (and add both projects to `Hearly.sln`):
   `<ProjectReference Include="..\Hearly.SettingsUi\Hearly.SettingsUi.csproj" />`
2. Replace the in-dock settings panel in `App.OpenSettings()` with something like:

```csharp
private HearlySettingsWindow? _settingsWindow;

private void OpenSettings()
{
    if (_settingsWindow is { IsVisible: true }) { _settingsWindow.Activate(); return; }
    var prefs = new HearlyPreferences(_settings.ExpandOnHover, _settings.OpenPanelOnLaunch, _settings.EnableAnimations);
    _settingsWindow = new HearlySettingsWindow(prefs, new SettingsEnvironment { AppVersion = "0.1.0" });
    if (_settingsError is not null) _settingsWindow.View.ShowNotice(_settingsError, isError: true);
    _settingsWindow.Saved += (_, e) =>
    {
        var next = new HearlySettings
        {
            ExpandOnHover = e.Preferences.ExpandOnHover,
            OpenPanelOnLaunch = e.Preferences.OpenPanelOnLaunch,
            EnableAnimations = e.Preferences.EnableAnimations,
        };
        if (!next.Save(HearlySettings.SettingsFilePath, out _settingsError)) { e.Reject(_settingsError ?? "Unable to save."); return; }
        _settings = next;
        _panel?.ApplyPreferences(next);
    };
    _settingsWindow.Closed += (_, _) => _settingsWindow = null;
    _settingsWindow.Show();
}
```

The existing `HearlySettings` load/save stays the only persistence.

## Build, test, preview

From `windows/`:

```
dotnet build src/Hearly.SettingsUi/Hearly.SettingsUi.csproj
dotnet run --project tests/Hearly.SettingsUi.Tests
dotnet run --project tests/Hearly.SettingsUi.Tests -- preview [General|Shortcuts|Audio|Privacy|About]
dotnet run --project tests/Hearly.SettingsUi.Tests -- screenshots <folder>
```

The preview opens a small stand-in host that keeps preferences in memory, logs Saved/Canceled, can reopen the window,
and has a switch to simulate a failed save.

## Notices

`SystemSettingsLauncher.cs` is adapted from Clicky for Windows (MIT). See `THIRD_PARTY_NOTICES.md` in this folder.
