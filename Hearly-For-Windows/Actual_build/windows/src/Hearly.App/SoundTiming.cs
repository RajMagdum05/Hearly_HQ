using System.Diagnostics;
using System.IO;

namespace Hearly.App;

/// <summary>
/// Optional timing log for checking that a sound starts with its animation. Off unless the environment variable
/// HEARLY_SOUND_TIMING=1 is set; then each mark is appended to %TEMP%\hearly-sound-timing.log with a millisecond
/// timestamp.
/// </summary>
internal static class SoundTiming
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("HEARLY_SOUND_TIMING") == "1";
    private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "hearly-sound-timing.log");

    internal static void Mark(string what)
    {
        if (!Enabled) return;
        try { File.AppendAllText(LogPath, $"{Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency:F1} {what}{Environment.NewLine}"); }
        catch (IOException) { }
    }
}
