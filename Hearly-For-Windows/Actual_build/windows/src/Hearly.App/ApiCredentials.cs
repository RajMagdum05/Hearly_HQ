using System.IO;

namespace Hearly.App;

/// <summary>Development-only workspace configuration, with deployment environment fallback.
/// Never copies credentials to output folders, logs, or app preferences.</summary>
internal static class ApiCredentials
{
    internal static string? Get(string name)
    {
        var path = FindWorkspaceEnv(AppContext.BaseDirectory);
        var value = path is null ? null : ReadValue(path, name);
        if (!string.IsNullOrWhiteSpace(value)) return value;
        value = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
    }

    internal static string? FindWorkspaceEnv(string startDirectory)
    {
        for (DirectoryInfo? directory = new(startDirectory); directory is not null; directory = directory.Parent)
        {
            // Anchor to the source workspace rather than the current process working directory.
            if (File.Exists(Path.Combine(directory.FullName, "windows", "Hearly.sln")))
                return Path.Combine(directory.FullName, ".env");
        }
        return null;
    }

    internal static string? ReadValue(string path, string name)
    {
        if (!File.Exists(path)) return null;
        string? result = null;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.Ordinal))
                line = line[7..].TrimStart();
            int separator = line.IndexOf('=');
            if (separator < 1 || !line[..separator].Trim().Equals(name, StringComparison.Ordinal)) continue;
            var value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
                value = value[1..^1];
            result = value;
        }
        return result;
    }
}
