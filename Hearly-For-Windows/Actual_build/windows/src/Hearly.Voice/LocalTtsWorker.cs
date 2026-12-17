using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Hearly.Voice;

/// <summary>Finds the local voice runtime (Python with Chatterbox and Kokoro) and its model folder.</summary>
public static class TtsRuntime
{
    /// <summary>Configured override, bundled runtime, or the centralized development runtime.</summary>
    public static string? PythonPath => PythonPathFor("kokoro");

    public static string? PythonPathFor(string engine)
    {
        var env = Environment.GetEnvironmentVariable("HEARLY_TTS_PYTHON");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var bundled = Path.Combine(AppContext.BaseDirectory, "Tts", "runtime", "python.exe");
        if (File.Exists(bundled)) return bundled;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var runtime = engine == "kokoro"
                ? Path.Combine(dir.FullName, "Runtimes", "Kokoro", "python.exe")
                : Path.Combine(dir.FullName, "Runtimes", "TTS", "Scripts", "python.exe");
            if (File.Exists(runtime)) return runtime;
            var dev = Path.Combine(dir.FullName, "voice", ".venv", "Scripts", "python.exe");
            if (File.Exists(dev)) return dev;
        }
        return null;
    }

    /// <summary>HEARLY_TTS_MODELS, else hf-home beside the runtime's venv (keeps multi-GB models off C:).</summary>
    public static string? ModelHome(string python)
    {
        var env = Environment.GetEnvironmentVariable("HEARLY_TTS_MODELS");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var models = Path.Combine(folder.FullName, "Models", "TTS", "huggingface");
            if (Directory.Exists(Path.Combine(models, "hub"))) return models;
        }
        var venv = Directory.GetParent(Path.GetDirectoryName(python)!);
        var home = venv?.Parent is { } root ? Path.Combine(root.FullName, "hf-home") : null;
        return home != null && Directory.Exists(home) ? home : null;
    }

    public static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "Tts", "worker.py");

    public static bool Installed => PythonPath is { } p && File.Exists(p) && File.Exists(WorkerPath);
}

/// <summary>One long-lived Python child per engine ("chatterbox" or "kokoro"), JSON lines over pipes.
/// The model loads once; a request that is cancelled while loading does not cancel the load.</summary>
public sealed class LocalTtsWorker(string engine, string? device = null) : ISpeechSynthesizer, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1);
    private readonly object _startLock = new();
    private Task<Process>? _starting;
    private volatile bool _disposed;

    public string Name => engine;
    public TimeSpan? LoadTime { get; private set; }
    public string? RuntimePath { get; private set; }
    public string? ModelPath { get; private set; }

    /// <summary>Starts the process and loads the model in the background (no-op if already started).</summary>
    public Task WarmUpAsync() => EnsureStarted();

    private Task<Process> EnsureStarted()
    {
        lock (_startLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_starting is { IsFaulted: true } or { IsCanceled: true }) _starting = null;
            return _starting ??= Task.Run(StartAsync);
        }
    }

    private async Task<Process> StartAsync()
    {
        var python = TtsRuntime.PythonPathFor(engine);
        if (python is null || !File.Exists(python) || !File.Exists(TtsRuntime.WorkerPath))
            throw new SpeechSynthesisException($"The local {engine} voice runtime is not installed.");
        var info = new ProcessStartInfo(python)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false)
        };
        foreach (var arg in new[] { "-B", "-u", TtsRuntime.WorkerPath, "--engine", engine })
            info.ArgumentList.Add(arg);
        if (device != null) { info.ArgumentList.Add("--device"); info.ArgumentList.Add(device); }
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        info.Environment["OMP_NUM_THREADS"] = "4";
        info.Environment["MKL_NUM_THREADS"] = "4";
        info.Environment["OPENBLAS_NUM_THREADS"] = "1";
        if (TtsRuntime.ModelHome(python) is { } home) info.Environment["HF_HOME"] = home;
        // Models are downloaded once by voice\setup; at runtime nothing is fetched.
        info.Environment["HF_HUB_OFFLINE"] = "1";

        var watch = Stopwatch.StartNew();
        var process = Process.Start(info) ?? throw new SpeechSynthesisException($"Cannot start the {engine} voice worker.");
        try
        {
            process.ErrorDataReceived += (_, _) => { }; // drain diagnostics
            process.BeginErrorReadLine();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var line = await process.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false)
                ?? throw new SpeechSynthesisException($"The {engine} voice worker exited while loading.");
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("error", out var error))
                throw new SpeechSynthesisException(error.GetString() ?? $"{engine} failed to load.");
            RuntimePath = doc.RootElement.TryGetProperty("python", out var runtimePath) ? runtimePath.GetString() : python;
            ModelPath = doc.RootElement.TryGetProperty("modelPath", out var modelPath) ? modelPath.GetString() : null;
            LoadTime = watch.Elapsed;
            return process;
        }
        catch { Stop(process); throw; }
    }

    public async Task<SpeechClip> SynthesizeAsync(string text, VoiceLanguage language, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Nothing to speak.", nameof(text));
        var process = await EnsureStarted().WaitAsync(token).ConfigureAwait(false);
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var request = JsonSerializer.Serialize(new { text, lang = language == VoiceLanguage.Hindi ? "hi" : "en" });
            try
            {
                await process.StandardInput.WriteLineAsync(request.AsMemory(), token).ConfigureAwait(false);
                await process.StandardInput.FlushAsync(token).ConfigureAwait(false);
                var line = await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false)
                    ?? throw new SpeechSynthesisException($"The {engine} voice worker exited.");
                var reply = JsonSerializer.Deserialize<WorkerReply>(line, Json)
                    ?? throw new SpeechSynthesisException($"The {engine} voice worker sent an empty reply.");
                if (reply.Error != null) throw new SpeechSynthesisException(reply.Error);
                if (string.IsNullOrEmpty(reply.Wav) || !(reply.Seconds > 0))
                    throw new SpeechSynthesisException($"The {engine} voice worker returned no audio.");
                var words = reply.Words?.Select(w => new WordTiming(w.Word, w.Start, w.End)).ToArray() ?? [];
                return new SpeechClip(Convert.FromBase64String(reply.Wav), TimeSpan.FromSeconds(reply.Seconds),
                    engine, TimeSpan.FromMilliseconds(reply.SynthMs), words);
            }
            catch (Exception ex) when (ex is not SpeechSynthesisException)
            {
                // A cancelled or broken exchange leaves the pipe out of step: restart the worker next time.
                Reset(process);
                token.ThrowIfCancellationRequested();
                throw new SpeechSynthesisException($"The {engine} voice worker failed: {ex.Message}", ex);
            }
        }
        finally { _gate.Release(); }
    }

    private void Reset(Process process)
    {
        lock (_startLock) { _starting = null; }
        Stop(process);
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
    }

    public void Dispose()
    {
        Task<Process>? starting;
        lock (_startLock) { _disposed = true; starting = _starting; _starting = null; }
        if (starting is { IsCompletedSuccessfully: true }) Stop(starting.Result);
        else starting?.ContinueWith(t => { if (t.IsCompletedSuccessfully) Stop(t.Result); }, TaskScheduler.Default);
    }

    private sealed record WorkerWord(string Word, double Start, double End);
    private sealed record WorkerReply(string? Error, string? Engine, int SampleRate, double Seconds, double SynthMs,
        string? Wav, WorkerWord[]? Words);
}
