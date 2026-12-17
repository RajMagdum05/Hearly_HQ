namespace Hearly.SettingsUi;

/// <summary>
/// The preferences the settings window can edit. The host owns persistence: it passes
/// the current values in and receives edited values through <see cref="SettingsView.Saved"/>.
/// Field names match Hearly.App's HearlySettings so the host can map them one to one.
/// </summary>
public sealed record HearlyPreferences(bool ExpandOnHover, bool OpenPanelOnLaunch, bool EnableAnimations, bool PlaySounds = true, bool StartWithWindows = true,
    bool AllowVisualUploads = false, bool PlayClickSounds = true)
{
    /// <summary>The same defaults Hearly.App uses when no settings file exists.</summary>
    public static HearlyPreferences Defaults { get; } = new(true, true, true);
}

/// <summary>Raised when the user saves. Carries the complete edited preference set.</summary>
public sealed class PreferencesSavedEventArgs(HearlyPreferences preferences) : EventArgs
{
    public HearlyPreferences Preferences { get; } = preferences;

    /// <summary>True when a handler called <see cref="Reject"/>.</summary>
    public bool IsRejected => RejectionMessage is not null;

    /// <summary>The message shown to the user when the host could not save.</summary>
    public string? RejectionMessage { get; private set; }

    /// <summary>
    /// Call from a Saved handler when persisting failed. The edits stay in place, the message
    /// is shown in the footer, and a hosting <see cref="HearlySettingsWindow"/> stays open.
    /// </summary>
    public void Reject(string message) =>
        RejectionMessage = string.IsNullOrWhiteSpace(message) ? "Settings could not be saved. Try again." : message;
}

/// <summary>One sidebar entry. Public only so WPF data templates can bind to it.</summary>
public sealed record NavEntry(SettingsPage Page, string Label, string Glyph, string Group, string Subtitle);

/// <summary>Sidebar pages, in display order.</summary>
public enum SettingsPage
{
    General,
    Shortcuts,
    Audio,
    Privacy,
    About,
    Apps,
}

/// <summary>
/// Optional facts and services the host can supply. Everything has a safe default,
/// so the component builds and previews without the host.
/// </summary>
public sealed class SettingsEnvironment
{
    /// <summary>Version text shown on the About page. Null shows "Development build".</summary>
    public string? AppVersion { get; init; }

    /// <summary>
    /// Whether Windows animation effects are on. Defaults to the live system value.
    /// When false, Hearly uses fades only regardless of the animations preference.
    /// </summary>
    public bool SystemAnimationsEnabled { get; init; } = System.Windows.SystemParameters.ClientAreaAnimation;

    /// <summary>
    /// Opens a Windows Settings page (an "ms-settings:" URI). Defaults to the shell.
    /// Tests replace this so nothing outside the process is launched.
    /// </summary>
    public Action<string> OpenSystemSettings { get; init; } = SystemSettingsLauncher.Open;
}
