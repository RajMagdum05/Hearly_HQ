using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Hearly.Audio;

public enum SpeechRoute : byte { Automatic, English, HindiHinglish }
public sealed record SpeechSegment(double Start, double End, string Text);
public sealed record RoutedTranscript(string Language, double Confidence, string Model, SpeechSegment[] Segments);

public interface IRoutedTranscriber : IAudioTranscriber
{
    Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token);
}

/// <summary>One offline CPU worker shared by playback and microphone. Requests use anonymous pipes.</summary>
public sealed class FasterWhisperTranscriber : IRoutedTranscriber, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1);
    private Process? _worker;
    private volatile bool _disposed;
    private volatile SpeechRoute _route;

    public SpeechRoute Route { get => _route; set => _route = value; }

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

    public static bool RuntimeInstalled => File.Exists(PythonPath) && File.Exists(WorkerPath);
    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "Stt", "worker.py");

    private Process StartWorker()
    {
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
            worker.BeginErrorReadLine(); // Drain diagnostics without recording any speech.
            // Below-normal priority starved inference during continuous playback.
            worker.PriorityClass = ProcessPriorityClass.Normal;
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

    public Task<RoutedTranscript> TranscribeRoutedAsync(ReadOnlyMemory<byte> pcm, CancellationToken token = default)
        => SendAsync(pcm, false, token);

    private volatile bool _resetContext;
    public void ResetPlaybackContext() => _resetContext = true;

    private async Task<RoutedTranscript> SendAsync(ReadOnlyMemory<byte> pcm, bool question, CancellationToken token)
    {
        if (pcm.IsEmpty || pcm.Length > QuestionAudioBuffer.MaximumBytes || pcm.Length % 2 != 0)
            throw new ArgumentException("Expected 16 kHz mono PCM within the microphone capture limit.", nameof(pcm));
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(3));
            var worker = _worker ??= StartWorker();
            // A cancelled pipe write can already have sent a partial frame. Reset both ends.
            try
            {
                var header = new byte[5];
                BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)pcm.Length);
                header[4] = (byte)Route;
                if (question || _resetContext) header[4] |= 0x80;
                _resetContext = question;
                var input = worker.StandardInput.BaseStream;
                await input.WriteAsync(header, deadline.Token).ConfigureAwait(false);
                await input.WriteAsync(pcm, deadline.Token).ConfigureAwait(false);
                await input.FlushAsync(deadline.Token).ConfigureAwait(false);
                var line = await worker.StandardOutput.ReadLineAsync(deadline.Token).ConfigureAwait(false)
                    ?? throw new TranscriptionException("Local speech worker exited. Check the runtime and both model installations.");
                using var json = JsonDocument.Parse(line);
                if (json.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                {
                    string message = error.GetString() ?? "Local speech processing failed.";
                    if (json.RootElement.TryGetProperty("rejected", out var rejected) && rejected.GetBoolean())
                        throw new LanguageRejectedException(message);
                    throw new TranscriptionException(message);
                }
                var result = json.RootElement.Deserialize<RoutedTranscript>(Json);
                if (result?.Segments is null || string.IsNullOrWhiteSpace(result.Language) || string.IsNullOrEmpty(result.Model) ||
                    !double.IsFinite(result.Confidence) || result.Confidence is < 0 or > 1)
                    throw new TranscriptionException("The local speech worker returned invalid metadata.");
                return result;
            }
            catch (LanguageRejectedException)
            {
                throw;
            }
            catch
            {
                Stop(worker);
                _worker = null;
                token.ThrowIfCancellationRequested();
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync(pcm, true, cancellationToken).ConfigureAwait(false);
        if (result.Segments.Length == 0)
            throw new TranscriptionException($"No transcript available ({result.Language}). Try the speech language override.");
        return string.Join(" ", result.Segments.Select(s => s.Text.Trim()));
    }

    public void Dispose()
    {
        _disposed = true;
        _gate.Wait();
        try { if (_worker != null) { Stop(_worker); _worker = null; } }
        finally { _gate.Release(); }
    }
}
