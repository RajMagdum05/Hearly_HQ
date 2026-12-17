using System.IO;
using Hearly.App;

internal static class ApiCredentialChecks
{
    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "hearly-env-check-" + Guid.NewGuid().ToString("N"));
        string nested = Path.Combine(root, "windows", "src", "app", "bin");
        Directory.CreateDirectory(nested);
        string env = Path.Combine(root, ".env");
        string solution = Path.Combine(root, "windows", "Hearly.sln");
        try
        {
            File.WriteAllText(solution, "");
            File.WriteAllLines(env, ["# Test values only", "GROQ_API_KEY=old", "export GROQ_API_KEY = \"fixture-key\"", "GNANI_API_KEY=", "SARVAM_API_KEY='fixture=other'"]);
            if (ApiCredentials.FindWorkspaceEnv(nested) != env ||
                ApiCredentials.ReadValue(env, "GROQ_API_KEY") != "fixture-key" ||
                ApiCredentials.ReadValue(env, "SARVAM_API_KEY") != "fixture=other" ||
                ApiCredentials.ReadValue(env, "GNANI_API_KEY") != "" ||
                ApiCredentials.ReadValue(env, "UNKNOWN") is not null)
                throw new InvalidOperationException("Credential configuration fixture failed.");
            Console.WriteLine("PASS: workspace .env resolution, key parsing and empty placeholders");
        }
        finally
        {
            File.Delete(env);
            File.Delete(solution);
            Directory.Delete(nested);
            Directory.Delete(Path.GetDirectoryName(nested)!);
            Directory.Delete(Path.Combine(root, "windows", "src"));
            Directory.Delete(Path.Combine(root, "windows"));
            Directory.Delete(root);
        }
    }
}
