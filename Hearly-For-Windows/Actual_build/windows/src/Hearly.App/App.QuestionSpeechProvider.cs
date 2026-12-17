using System.Net.Http;
using System.Windows;
using Hearly.Audio;
using Forms = System.Windows.Forms;

namespace Hearly.App;

public partial class App
{
    private static readonly HttpClient QuestionSpeechHttp = new(new HttpClientHandler { AllowAutoRedirect = false });
    private Forms.ToolStripMenuItem? _gnaniQuestionSpeech, _groqQuestionSpeech;

    private void AddQuestionSpeechOption()
    {
        _gnaniQuestionSpeech = new Forms.ToolStripMenuItem("Use Gnani for spoken questions", null,
            (_, _) => Dispatcher.Invoke(() => ToggleQuestionSpeechProvider(useGroq: false))) { Enabled = !_captureTestProfile };
        _groqQuestionSpeech = new Forms.ToolStripMenuItem("Use Groq for spoken questions", null,
            (_, _) => Dispatcher.Invoke(() => ToggleQuestionSpeechProvider(useGroq: true))) { Enabled = !_captureTestProfile };
        UpdateQuestionSpeechOptions();
        _menu?.Items.Add(_gnaniQuestionSpeech);
        _menu?.Items.Add(_groqQuestionSpeech);
    }

    private void UpdateQuestionSpeechOptions()
    {
        if (_gnaniQuestionSpeech is not null)
            _gnaniQuestionSpeech.Checked = !_settings.UseGroqQuestionSpeech && _settings.UseGnaniQuestionSpeech;
        if (_groqQuestionSpeech is not null) _groqQuestionSpeech.Checked = _settings.UseGroqQuestionSpeech;
    }

    private void ToggleQuestionSpeechProvider(bool useGroq)
    {
        bool wasGnani = _settings.UseGnaniQuestionSpeech, wasGroq = _settings.UseGroqQuestionSpeech;
        bool enable = useGroq ? !wasGroq : !wasGnani || wasGroq;
        string name = useGroq ? "Groq" : "Gnani";
        string keyName = useGroq ? "GROQ_API_KEY" : "GNANI_API_KEY";
        if (enable && ReadQuestionSpeechKey(keyName) is null)
        {
            System.Windows.MessageBox.Show($"Set {keyName} to use {name} for spoken questions.",
                "Spoken question transcription");
            return;
        }
        if (enable && System.Windows.MessageBox.Show(
                $"Allow Hearly to send microphone recordings of your spoken questions (up to 30 seconds) to {name} for transcription?",
                "Spoken question transcription", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _settings.UseGnaniQuestionSpeech = enable && !useGroq;
        _settings.UseGroqQuestionSpeech = enable && useGroq;
        if (!_settings.Save(SettingsPath, out _settingsError))
        {
            _settings.UseGnaniQuestionSpeech = wasGnani;
            _settings.UseGroqQuestionSpeech = wasGroq;
            _panel?.SetSettingsFeedback(_settingsError ?? "Could not save the speech provider.");
            return;
        }
        CancelTranscription();
        UpdateQuestionSpeechOptions();
    }

    private static string? ReadQuestionSpeechKey(string name)
    {
        try { return ApiCredentials.Get(name); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { return null; }
    }

    private (IAudioTranscriber? Provider, string? Name) GetCloudQuestionProvider(int audioBytes)
    {
        if (_captureTestProfile) return default;
        if (_settings.UseGroqQuestionSpeech)
        {
            if (audioBytes <= GroqQuestionTranscriber.MaxAudioBytes && ReadQuestionSpeechKey("GROQ_API_KEY") is { } groq)
                return (new GroqQuestionTranscriber(QuestionSpeechHttp, groq, _userSpeech.Route), "Groq");
            return default;
        }
        if (_settings.UseGnaniQuestionSpeech && audioBytes <= GnaniQuestionTranscriber.MaxAudioBytes &&
            ReadQuestionSpeechKey("GNANI_API_KEY") is { } gnani)
            return (new GnaniQuestionTranscriber(QuestionSpeechHttp, gnani, _userSpeech.Route), "Gnani");
        return default;
    }
}
