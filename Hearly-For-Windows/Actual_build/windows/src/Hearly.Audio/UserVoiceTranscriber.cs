using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Hearly.Audio;

/// <summary>
/// Speech-to-text for the user's own voice: spoken questions and the wake-word check. It runs its own worker
/// (Stt\user_worker.py, its own process and loaded models), separate from <see cref="FasterWhisperTranscriber"/>
/// which transcribes laptop audio, so the two never wait for, reconfigure or crash each other.
/// </summary>
public sealed class UserVoiceTranscriber : IAudioTranscriber, IDisposable
{
    private const byte WakeMode = 3, HintedWakeMode = 4;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1);
    private Process? _worker;
    private volatile bool _disposed;

    /// <summary>The language chosen in the tray menu. Automatic detects English or Hindi per question and never
    /// refuses a question for an unsure detection (it is transcribed as English).</summary>
    public SpeechRoute Route { get; set; } = SpeechRoute.Automatic;

    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "Stt", "user_worker.py");
    public static bool RuntimeInstalled => File.Exists(PythonPath) && File.Exists(WorkerPath);

    public async Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await SendAsync(pcm, (byte)Route, TimeSpan.FromMinutes(3), cancellationToken).ConfigureAwait(false);
            if (result.Segments.Length == 0)
                throw new TranscriptionException($"No speech heard ({result.Language}). Try again a little closer to the microphone.");
            return string.Join(" ", result.Segments.Select(s => s.Text.Trim()));
        }
        finally { _gate.Release(); }
    }

    /// <summary>Transcribes a short wake utterance, or returns null when a question is being transcribed or speech
    /// is unavailable. Never waits for a question. <paramref name="hinted"/> tells the decoder how "Hearly" is
    /// spelled; use it only when the utterance already sounds like the wake phrase.</summary>
    public async Task<string?> TryTranscribeWakeAsync(byte[] pcm, bool hinted)
    {
        if (!_gate.Wait(0)) return null;
        try
        {
            var result = await SendAsync(pcm, hinted ? HintedWakeMode : WakeMode, TimeSpan.FromSeconds(10), CancellationToken.None).ConfigureAwait(false);
            return string.Join(" ", result.Segments.Select(s => s.Text.Trim()));
        }
        catch (Exception ex) when (ex is TranscriptionException or IOException or InvalidOperationException
                                       or OperationCanceledException or ArgumentException) { return null; }
        finally { _gate.Release(); }
    }

    /// <summary>Starts the worker now (it loads the English model and decodes once), so the first check is fast.</summary>
    public Task WarmUpAsync() => Task.Run(() =>
    {
        if (!_gate.Wait(0)) return;
        try { _worker ??= StartWorker(); }
        catch (Exception ex) when (ex is TranscriptionException or ObjectDisposedException or System.ComponentModel.Win32Exception) { }
        finally { _gate.Release(); }
    });

    /// <summary>The local speech runtime's Python (also runs wake word voice training).</summary>
    public static string PythonExecutable => PythonPath;

    private static string PythonPath => Environment.GetEnvironmentVariable("HEARLY_STT_PYTHON") ?? InstalledPython();
    private static string InstalledPython()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "Stt", "runtime", "python.exe");
        if (File.Exists(bundled)) return bundled;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var runtime = Path.Combine(folder.FullName, "Runtimes", "STT", "python.exe");
            if (File.Exists(runtime)) return runtime;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Hearly", "Stt", "Scripts", "python.exe");
    }

    private Process StartWorker()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!RuntimeInstalled)
            throw new TranscriptionException("Local speech setup is missing. Install the Hearly STT runtime and both models.");
        var info = new ProcessStartInfo(PythonPath)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        info.ArgumentList.Add("-B");
        info.ArgumentList.Add("-u");
        info.ArgumentList.Add(WorkerPath);
        info.Environment["HF_HUB_OFFLINE"] = "1";
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        var worker = Process.Start(info) ?? throw new TranscriptionException("Cannot start the local speech worker.");
        try
        {
            worker.BeginErrorReadLine();
            // A wake check must answer while the user waits, so it is not starved by laptop transcription.
            worker.PriorityClass = ProcessPriorityClass.AboveNormal;
            return worker;
        }
        catch { Stop(worker); throw; }
    }

    private static void Stop(Process worker)
    {
        try { if (!worker.HasExited) worker.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        finally { worker.Dispose(); }
    }

    private async Task<RoutedTranscript> SendAsync(ReadOnlyMemory<byte> pcm, byte mode, TimeSpan limit, CancellationToken token)
    {
        if (pcm.IsEmpty || pcm.Length > QuestionAudioBuffer.MaximumBytes || pcm.Length % 2 != 0)
            throw new ArgumentException("Expected 16 kHz mono PCM within the microphone capture limit.", nameof(pcm));
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(limit);
        var worker = _worker ??= StartWorker();
        try
        {
            var header = new byte[5];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)pcm.Length);
            header[4] = mode;
            var input = worker.StandardInput.BaseStream;
            await input.WriteAsync(header, deadline.Token).ConfigureAwait(false);
            await input.WriteAsync(pcm, deadline.Token).ConfigureAwait(false);
            await input.FlushAsync(deadline.Token).ConfigureAwait(false);
            var line = await worker.StandardOutput.ReadLineAsync(deadline.Token).ConfigureAwait(false)
                ?? throw new TranscriptionException("Local speech worker exited. Check the runtime and both model installations.");
            using var json = JsonDocument.Parse(line);
            if (json.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                throw new TranscriptionException(error.GetString() ?? "Local speech processing failed.");
            return json.RootElement.Deserialize<RoutedTranscript>(Json) is { Segments: not null } result
                ? result : throw new TranscriptionException("The local speech worker returned invalid data.");
        }
        catch (TranscriptionException) when (!worker.HasExited) { throw; }
        catch
        {
            // A cancelled or broken exchange can leave half a frame in the pipe: restart the worker next time.
            Stop(worker);
            _worker = null;
            token.ThrowIfCancellationRequested();
            throw;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _gate.Wait();
        try { if (_worker != null) { Stop(_worker); _worker = null; } }
        finally { _gate.Release(); }
    }
}
