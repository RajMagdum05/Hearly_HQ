using System.Diagnostics;

namespace Hearly.SettingsUi;

// Adapted from Clicky for Windows, src/Clicky/Audio/BuddyDictationManager.cs
// (OpenMicrophonePrivacySettings) at d6539242fff5c70496f6bab8fac944ba123ae98b.
// MIT License; see THIRD_PARTY_NOTICES.md in this directory.
internal static class SystemSettingsLauncher
{
    public const string MicrophonePrivacy = "ms-settings:privacy-microphone";
    public const string Sound = "ms-settings:sound";

    public static void Open(string settingsUri)
    {
        if (!settingsUri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only Windows Settings pages can be opened.", nameof(settingsUri));
        try
        {
            Process.Start(new ProcessStartInfo { FileName = settingsUri, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The Settings app is unavailable (for example on a stripped-down image); nothing useful to do.
        }
    }
}
