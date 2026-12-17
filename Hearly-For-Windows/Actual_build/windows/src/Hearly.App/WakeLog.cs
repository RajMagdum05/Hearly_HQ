using System.IO;

namespace Hearly.App;

/// <summary>
/// Rolling local log of what the wake-word listener heard (%LocalAppData%\Hearly\logs\wake.log), so missed or
/// false wakes can be checked against real speech. Only wake-phrase results and short utterances carry text;
/// longer speech is logged by its length alone. Stays on this PC. When the file passes 512 KB it becomes
/// wake.1.log and a new one starts.
/// </summary>
internal static class WakeLog
{
    private const long MaximumBytes = 512 * 1024;
    private static readonly object Gate = new();
    private static readonly string Folder = Environment.GetEnvironmentVariable("HEARLY_LOG_DIRECTORY") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearly", "logs");
    internal static string FilePath { get; } = Path.Combine(Folder, "wake.log");

    internal static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > MaximumBytes)
                    File.Move(FilePath, Path.Combine(Folder, "wake.1.log"), overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
