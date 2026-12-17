using System.IO;
using System.Text.Json;

namespace Hearly.App;

// Adapted from mesomya/clicky-windows src/Clicky/ClickySettings.cs
// at d6539242fff5c70496f6bab8fac944ba123ae98b. MIT; see THIRD_PARTY_NOTICES.md.
internal sealed class HearlySettings
{
    public bool ExpandOnHover { get; set; } = true;
    public bool OpenPanelOnLaunch { get; set; } = true;
    public bool EnableAnimations { get; set; } = true;
    public bool PlaySounds { get; set; } = true;
    /// <summary>The click on buttons and switches; separate from <see cref="PlaySounds"/>.</summary>
    public bool PlayClickSounds { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    public bool AllowVisualUploads { get; set; }
    public bool UseGnaniQuestionSpeech { get; set; }
    public bool UseGroqQuestionSpeech { get; set; }

    internal static string SettingsFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hearly", "settings.json");
    private static readonly object SaveLock = new();

    internal static HearlySettings Load(string path, out string? error)
    {
        error = null;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<HearlySettings>(File.ReadAllText(path)) ?? new HearlySettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = "Settings could not be read. Defaults are in use.";
        }
        return new HearlySettings();
    }

    internal bool Save(string path, out string? error)
    {
        error = null;
        lock (SaveLock)
        {
            // Use the upstream JSON format, but replace the file atomically and report failure.
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporary, path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = "Settings could not be saved. Try again.";
                return false;
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
