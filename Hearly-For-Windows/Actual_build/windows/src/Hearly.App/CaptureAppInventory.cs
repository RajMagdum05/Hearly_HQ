using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Hearly.Listen;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Hearly.App;

internal sealed record InstalledCaptureApp(CaptureApp App, bool EnabledByDefault);

internal static class CaptureAppInventory
{
    private const string BrowserClients = @"Software\Clients\StartMenuInternet";
    private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private static readonly Dictionary<string, (string Name, string Company)> BrowserDefaults =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["chrome.exe"] = ("Google Chrome", "Google LLC"),
            ["msedge.exe"] = ("Microsoft Edge", "Microsoft Corporation"),
            ["firefox.exe"] = ("Mozilla Firefox", "Mozilla Corporation"),
            ["brave.exe"] = ("Brave", "Brave Software, Inc.")
        };

    internal static IReadOnlyList<InstalledCaptureApp> ScanInstalled()
    {
        var found = new Dictionary<string, InstalledCaptureApp>(StringComparer.OrdinalIgnoreCase);
        void Add(CaptureApp app, bool enabledByDefault)
        {
            if (!found.TryGetValue(app.Id, out var existing) || !existing.EnabledByDefault && enabledByDefault)
                found[app.Id] = new(app, enabledByDefault);
        }

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            ReadChildren(root, BrowserClients, registration =>
            {
                using var command = registration.OpenSubKey(@"shell\open\command");
                var path = ExecutablePath(command?.GetValue(null) as string);
                if (path is null) return;
                var name = registration.GetValue(null) as string;
                var version = FileVersionInfo.GetVersionInfo(path);
                bool enabled = BrowserDefaults.TryGetValue(Path.GetFileName(path), out var known) &&
                    string.Equals(version.CompanyName?.Trim(), known.Company, StringComparison.OrdinalIgnoreCase);
                Add(FromPath(path, enabled ? known.Name : name ?? DisplayName(path)), enabled);
            });

            ReadChildren(root, Uninstall, registration =>
            {
                if (registration.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name)) return;
                var publisher = registration.GetValue("Publisher") as string;
                var path = ExecutablePath(registration.GetValue("DisplayIcon") as string);
                var meetingExe = KnownMeetingExecutable(name, publisher);
                if (meetingExe is not null && (path is null ||
                    !string.Equals(Path.GetFileName(path), meetingExe, StringComparison.OrdinalIgnoreCase)))
                    path = FindMeetingExecutable(registration.GetValue("InstallLocation") as string, meetingExe);
                if (path is null) return;
                bool enabled = meetingExe is not null && string.Equals(
                    Path.GetFileName(path), meetingExe, StringComparison.OrdinalIgnoreCase);
                Add(FromPath(path, name), enabled);
            });
        }

        using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);
        ReadChildren(user, @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages", package =>
        {
            var fullName = package.Name[(package.Name.LastIndexOf('\\') + 1)..];
            var pieces = fullName.Split('_');
            if (pieces.Length != 5 || pieces[0].Length == 0 || pieces[4].Length == 0 ||
                !Version.TryParse(pieces[1], out _)) return;
            var family = pieces[0] + "_" + pieces[4];
            bool teams = string.Equals(family, "MSTeams_8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase);
            Add(new("package:" + family, teams ? "Microsoft Teams" : pieces[0]), teams);
        });

        return found.Values.OrderBy(app => app.App.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal static CaptureApp? Resolve(AudioSource source)
    {
        try
        {
            using var process = Process.GetProcessById(source.ProcessId);
            if (process.StartTime.ToUniversalTime() != source.StartedUtc || process.HasExited) return null;
            using var handle = OpenProcess(0x1000, false, source.ProcessId);
            if (handle.IsInvalid) return null;

            var image = new StringBuilder(32768);
            int imageLength = image.Capacity;
            if (!QueryFullProcessImageName(handle, 0, image, ref imageLength) || process.HasExited) return null;
            string imagePath = Path.GetFullPath(image.ToString());

            uint packageLength = 0;
            int result = GetPackageFullName(handle, ref packageLength, null);
            if (result == 122 && packageLength is > 0 and < 1024)
            {
                var fullName = new StringBuilder((int)packageLength);
                if (GetPackageFullName(handle, ref packageLength, fullName) != 0) return null;
                uint rootLength = 0;
                if (GetPackagePathByFullName(fullName.ToString(), ref rootLength, null) != 122 ||
                    rootLength is 0 or > 32768) return null;
                var root = new StringBuilder((int)rootLength);
                if (GetPackagePathByFullName(fullName.ToString(), ref rootLength, root) != 0) return null;
                var packageRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.ToString())) + Path.DirectorySeparatorChar;
                if (imagePath.StartsWith(packageRoot, StringComparison.OrdinalIgnoreCase))
                {
                    uint familyLength = 0;
                    if (GetPackageFamilyName(handle, ref familyLength, null) != 122 ||
                        familyLength is 0 or > 1024) return null;
                    var family = new StringBuilder((int)familyLength);
                    return GetPackageFamilyName(handle, ref familyLength, family) == 0 && !process.HasExited
                        ? new("package:" + family, process.ProcessName) : null;
                }
                // A desktop executable launched by a packaged host can inherit its package
                // context. Its own executable path keeps that grant scoped to the desktop app.
            }
            else if (result != 15700) return null; // APPMODEL_ERROR_NO_PACKAGE

            var path = ExecutablePath(imagePath);
            return path is null || process.HasExited ? null : FromPath(path, DisplayName(path));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException
            or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return null; }
    }

    internal static CaptureApp FromPath(string path, string name) => new("exe:" + Path.GetFullPath(path), name);

    private static string? KnownMeetingExecutable(string name, string? publisher)
    {
        if (name.StartsWith("Zoom", StringComparison.OrdinalIgnoreCase) &&
            publisher?.StartsWith("Zoom ", StringComparison.OrdinalIgnoreCase) == true) return "Zoom.exe";
        if ((name.Equals("Discord", StringComparison.OrdinalIgnoreCase) ||
             name.StartsWith("Discord ", StringComparison.OrdinalIgnoreCase)) &&
            publisher?.StartsWith("Discord", StringComparison.OrdinalIgnoreCase) == true) return "Discord.exe";
        if (name.StartsWith("Microsoft Teams", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(publisher, "Microsoft Corporation", StringComparison.OrdinalIgnoreCase)) return "Teams.exe";
        return null;
    }

    private static string? FindMeetingExecutable(string? directory, string file)
    {
        if (string.IsNullOrWhiteSpace(directory)) return null;
        var folder = Environment.ExpandEnvironmentVariables(directory.Trim().Trim('"'));
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)) return null;
        var directly = ExecutablePath(Path.Combine(folder, file));
        if (directly is not null) return directly;
        return Directory.EnumerateDirectories(folder, "app-*")
            .Select(path => (Path: path, Version: Version.TryParse(Path.GetFileName(path)[4..], out var v) ? v : null))
            .OrderByDescending(entry => entry.Version)
            .Select(entry => ExecutablePath(Path.Combine(entry.Path, file)))
            .FirstOrDefault(path => path is not null);
    }

    private static string? ExecutablePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var text = Environment.ExpandEnvironmentVariables(command.Trim());
        int end = text.StartsWith('"') ? text.IndexOf('"', 1) : text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4;
        if (end <= 3) return null;
        var path = text.StartsWith('"') ? text[1..end] : text[..end];
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
        return Path.GetFullPath(path);
    }

    private static string DisplayName(string path)
    {
        var name = FileVersionInfo.GetVersionInfo(path).FileDescription;
        return string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(path) : name;
    }

    private static void ReadChildren(RegistryKey root, string path, Action<RegistryKey> read)
    {
        try
        {
            using var parent = root.OpenSubKey(path);
            if (parent is null) return;
            foreach (var name in parent.GetSubKeyNames())
            {
                try
                {
                    using var child = parent.OpenSubKey(name);
                    if (child is not null) read(child);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                    or System.Security.SecurityException or System.ComponentModel.Win32Exception) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, int flags, StringBuilder path, ref int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFamilyName(SafeProcessHandle process, ref uint length, StringBuilder? family);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFullName(SafeProcessHandle process, ref uint length, StringBuilder? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagePathByFullName(string packageFullName, ref uint length, StringBuilder? path);
}

