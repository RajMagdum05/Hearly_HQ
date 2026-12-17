using Microsoft.Win32;

namespace Hearly.App;

/// <summary>
/// "Start with Windows": a per-user Run entry that starts Hearly at sign-in. Hearly always starts hidden
/// (the capsule waits for "Hey Hearly" or Alt+X), so nothing appears on screen at sign-in.
/// The entry points at the running executable and is rewritten when that path changes.
/// </summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", ValueName = "Hearly";

    internal static string Command => $"\"{Environment.ProcessPath}\"";

    internal static string? Current()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    /// <summary>Adds, updates or removes the entry. Returns false when the registry could not be written.</summary>
    internal static bool Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled)
            {
                if (key.GetValue(ValueName) as string != Command) key.SetValue(ValueName, Command);
            }
            else if (key.GetValue(ValueName) is not null) key.DeleteValue(ValueName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception) { return false; }
    }
}
