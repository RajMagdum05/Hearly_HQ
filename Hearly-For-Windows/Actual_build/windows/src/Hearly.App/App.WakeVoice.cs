using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using Hearly.Audio;

namespace Hearly.App;

/// <summary>
/// "Teach Hearly my voice" (tray menu): records the user saying "Hey Hearly" <see cref="VoiceClipCount"/> times in the
/// capsule, then fine-tunes the wake word model on those clips with the local speech runtime (offline, about a minute)
/// and restarts wake word detection with the personalized model. Clips stay in
/// %LocalAppData%\Hearly\WakeWord\MyVoice; WAV files dropped there by hand are used too. Deleting
/// %LocalAppData%\Hearly\WakeWord\hey_hearly.bin goes back to the shipped model.
/// </summary>
public partial class App
{
    private const int VoiceClipCount = 12;
    private static readonly TimeSpan VoiceClipLength = TimeSpan.FromSeconds(2.2);
    private static readonly TimeSpan VoiceClipGap = TimeSpan.FromSeconds(0.9);
    private bool _teachingVoice;

    private static string VoiceClipDirectory => Path.Combine(HeyHearlyModel.PersonalDirectory, "MyVoice");

    private async void TeachWakeVoice()
    {
        if (_teachingVoice || _panel is null || _capture is not null) return;
        if (!UserVoiceTranscriber.RuntimeInstalled || !HeyHearlyModel.Installed)
        {
            _visibility?.Wake();
            _panel.OpenQuestionComposer(null, focus: false);
            _panel.SetQuestionStatus(QuestionUiState.Error, "Voice training needs the local speech runtime and the wake word model.");
            return;
        }
        _teachingVoice = true;
        // The wake word must not answer the recordings themselves.
        _wakeWord?.Dispose();
        _wakeWord = null;
        try
        {
            Directory.CreateDirectory(VoiceClipDirectory);
            _visibility?.Wake();
            _panel.OpenQuestionComposer(null, focus: false);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            for (int i = 1; i <= VoiceClipCount; i++)
            {
                _panel.SetVoiceMode(true);
                _panel.SetVoiceCaptureActive(true);
                _panel.SetQuestionStatus(QuestionUiState.Listening,
                    $"Say “Hey Hearly” in your normal voice ({i} of {VoiceClipCount})");
                var pcm = await RecordClipAsync(VoiceClipLength);
                _panel.SetVoiceCaptureActive(false);
                WriteWave(Path.Combine(VoiceClipDirectory, $"hey-hearly-{stamp}-{i:00}.wav"), pcm);
                Array.Clear(pcm);
                await Task.Delay(VoiceClipGap);
            }
            _panel.SetVoiceMode(false);
            _panel.SetQuestionStatus(QuestionUiState.Thinking, "Learning your voice. This takes about a minute.");
            var result = await Task.Run(RunPersonalizer);
            _panel.SetQuestionStatus(result.Ok ? QuestionUiState.Ready : QuestionUiState.Error, result.Message);
            WakeLog.Write("voice training: " + result.Log);
        }
        catch (Exception ex)
        {
            _panel.SetVoiceCaptureActive(false);
            _panel.SetVoiceMode(false);
            _panel.SetQuestionStatus(QuestionUiState.Error, "Voice training failed: " + ex.Message);
        }
        finally
        {
            _teachingVoice = false;
            if (!_quitRequested) StartWakeWord();
        }
    }

    private async Task<byte[]> RecordClipAsync(TimeSpan length)
    {
        using var capture = new MicrophoneCapture();
        capture.Start();
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < length)
        {
            await Task.Delay(40);
            capture.Drain();
            _panel?.SetMicLevel(capture.Level.VisualPeak);
        }
        return capture.Stop();
    }

    private static void WriteWave(string path, byte[] pcm)
    {
        using var file = new BinaryWriter(File.Create(path));
        file.Write("RIFF"u8); file.Write(36 + pcm.Length); file.Write("WAVE"u8);
        file.Write("fmt "u8); file.Write(16); file.Write((short)1); file.Write((short)1);
        file.Write(QuestionAudioBuffer.SampleRate); file.Write(QuestionAudioBuffer.BytesPerSecond);
        file.Write((short)2); file.Write((short)16);
        file.Write("data"u8); file.Write(pcm.Length); file.Write(pcm);
    }

    private static (bool Ok, string Message, string Log) RunPersonalizer()
    {
        var info = new ProcessStartInfo(UserVoiceTranscriber.PythonExecutable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in new[] { "-B", Path.Combine(AppContext.BaseDirectory, "WakeWord", "personalize.py"),
                     "--clips", VoiceClipDirectory, "--models", HeyHearlyModel.ModelDirectory,
                     "--out", HeyHearlyModel.PersonalClassifierPath })
            info.ArgumentList.Add(arg);
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start the speech runtime.");
        var errors = process.StandardError.ReadToEndAsync();
        string? last = null;
        while (process.StandardOutput.ReadLine() is { } line) if (line.StartsWith('{')) last = line;
        process.WaitForExit();
        if (last is null) return (false, "Voice training failed. See the wake log.", errors.Result.Trim());
        using var json = JsonDocument.Parse(last);
        var root = json.RootElement;
        if (root.TryGetProperty("error", out var error)) return (false, error.GetString() ?? "Voice training failed.", last);
        double before = root.GetProperty("heldout_recall_before").GetDouble(), after = root.GetProperty("heldout_recall_after").GetDouble();
        return (true, $"Hearly knows your voice now. Clips it had not trained on: {before:P0} heard before, {after:P0} now.", last);
    }
}
