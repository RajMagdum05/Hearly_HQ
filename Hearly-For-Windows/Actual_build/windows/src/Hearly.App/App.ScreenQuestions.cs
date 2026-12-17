using System.IO;
using System.Net.Http;
using System.Text.Json;
using Hearly.Retrieval;

namespace Hearly.App;

public partial class App
{
    private static readonly HttpClient ScreenQuestionHttp = new();
    private readonly AnswerNarrator _answerNarrator = new();
    private readonly ScreenQuestionModels? _questionModels;
    public App() { }
    internal App(ScreenQuestionModels models, Hearly.Listen.LocalTranscriptStore store, CapturePermissions permissions)
    {
        _questionModels = models;
        _transcriptStore = store;
        _capturePermissions = permissions;
    }
    private CancellationTokenSource? _screenQuestion;

    internal static bool IsExplicitScreenQuestion(string question) => ScreenQuestion.NeedsCurrentScreen(question);

    private void AddVisualUploadsOption() => _menu?.Items.Add("Visual question privacy", null, (_, _) =>
        Dispatcher.Invoke(() =>
        {
            OpenSettings();
            _settingsView?.Navigate(Hearly.SettingsUi.SettingsPage.Privacy);
        }));

    private sealed record PreviousQuestion(string Topic, Guid Session, string? App);
    private PreviousQuestion? _previousQuestion;

    private async void BeginScreenQuestion(string question, bool current, QuestionContext? context)
    {
        CancelScreenQuestion();
        using var operation = new CancellationTokenSource();
        _screenQuestion = operation;
        _demo.Cancel();
        _panel?.OpenQuestionComposer(context, focus: false);
        _panel?.SetVoiceMode(false);
        _panel?.SetQuestionStatus(QuestionUiState.Thinking, "Preparing your answer.");
        _pushToTalk?.SetCancelEnabled(true);
        var frames = new List<ScreenModelImage>();
        try
        {
            WindowFrame? explicitFrame = current ? await CaptureExplicitScreenAsync(context, operation.Token) : null;
            if (explicitFrame is not null) frames.Add(new(explicitFrame, true));
            var previous = QuestionRetrieval.NeedsSubject(question) ? _previousQuestion : null;
            _previousQuestion = null;
            if (!current && QuestionRetrieval.NeedsSubject(question) && previous is null)
            {
                ShowScreenReply(question, "What would you like me to explain? You can name a topic, an earlier moment, or the current screen.");
                return;
            }
            var retrieved = current ? new QuestionEvidence(EvidencePath.ScreenshotAndTranscript,
                    await ReadCurrentScreenTranscriptAsync(explicitFrame, operation.Token))
                : await RetrieveQuestionAsync(previous?.Topic ?? question, context, operation.Token, previous);
            var evidence = retrieved.Sources;
            operation.Token.ThrowIfCancellationRequested();
            if (retrieved.Clarification is { } message)
            {
                ShowScreenReply(question, message);
                return;
            }
            if (current && explicitFrame is null && evidence.Transcript.Count == 0)
            {
                ShowScreenReply(question, "Screen context is unavailable for the window you asked about.");
                return;
            }

            bool upload = _settings.AllowVisualUploads;
            var models = _questionModels ?? new ScreenQuestionModels(ScreenQuestionHttp, ApiCredentials.Get("OPENAI_API_KEY"));
            if (!current && upload && models.Configured)
            {
                foreach (var selected in evidence.Frames)
                {
                    var item = selected.Observation;
                    if (_capturePermissions?.Allows(item.Target.App.Id) != true) continue;
                    var frame = await Task.Run(() => _automaticScreenHistory.Copy(item.FrameId), operation.Token);
                    if (frame is null) continue;
                    if (operation.IsCancellationRequested || _capturePermissions?.Allows(item.Target.App.Id) != true ||
                        !_settings.AllowVisualUploads)
                    {
                        frame.Dispose();
                        operation.Token.ThrowIfCancellationRequested();
                        continue;
                    }
                    frames.Add(new(frame, false));
                }
            }
            upload = _settings.AllowVisualUploads;

            string? gap = retrieved.Path != EvidencePath.ScreenshotAndTranscript ? null : !current && evidence.VisualState == VisualEvidenceState.ImageExpired ? "The historical images have expired." :
                !upload ? "Image uploads are off in Privacy settings." :
                !models.Configured ? "The Sol answer provider is unavailable." :
                frames.Count == 0 ? "Screen context is unavailable for this question." : null;
            if (!upload || !models.Configured)
            {
                foreach (var image in frames) image.Frame.Dispose();
                frames.Clear();
            }

            if (evidence.AppId.Length > 0 && _capturePermissions?.Allows(evidence.AppId) != true)
            {
                ShowScreenReply(question, "Capture permission for that source has changed.");
                return;
            }
            string? answer = await models.AnswerAsync(question, frames, evidence.Transcript, evidence.ScreenText,
                operation.Token, retrieved.Path == EvidencePath.QuestionOnly, previous?.Topic);
            if (operation.IsCancellationRequested || !ReferenceEquals(_screenQuestion, operation)) return;
            if (string.IsNullOrWhiteSpace(answer) && evidence.Transcript.Count > 0)
                answer = "Retrieved transcript excerpts:" + Environment.NewLine + string.Join(Environment.NewLine,
                    evidence.Transcript.Select(row => $"[{row.StartUtc.ToLocalTime():HH:mm:ss}] {row.Text}"));
            if (!current && !string.IsNullOrWhiteSpace(answer))
                _previousQuestion = new(previous?.Topic ?? question, evidence.CaptureSessionId, evidence.AppId);
            ShowScreenReply(question, gap is null ? answer ?? "An answer model is unavailable for this question." :
                string.IsNullOrWhiteSpace(answer) ? gap : gap + Environment.NewLine + Environment.NewLine + answer);
            if (!string.IsNullOrWhiteSpace(answer)) _answerNarrator.Speak(answer);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            ShowScreenReply(question, "The screen request timed out or its image expired.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or InvalidOperationException or KeyNotFoundException)
        {
            ShowScreenReply(question, "The screen answer is unavailable. Sol did not return a usable answer.");
        }
        finally
        {
            foreach (var image in frames) image.Frame.Dispose();
            if (ReferenceEquals(_screenQuestion, operation))
            {
                _screenQuestion = null;
                _pushToTalk?.SetCancelEnabled(false);
            }
        }
    }

    private async Task<ScreenEvidence> ReadCurrentScreenTranscriptAsync(WindowFrame? frame, CancellationToken token)
    {
        var now = ScreenExpiryNow();
        var empty = ScreenEvidence.Missing(now);
        if (frame is null || !_screenFrameVerified || _screenWindowTarget != frame.Target ||
            _screenAudioMonitor is not { } monitor || !IsCurrentScreenSource(monitor, frame.Target.App.Id))
            return empty;

        var session = monitor.CaptureSessionId;
        var app = frame.Target.App.Id;
        var moment = frame.CapturedAt;
        var transcript = await Task.Run(() => _transcriptStore.ReadRecent(token)
            .Where(row => row.CaptureSessionId == session && string.Equals(row.CaptureAppId, app, StringComparison.OrdinalIgnoreCase)
                && row.EndUtc <= moment && row.EndUtc >= moment.AddSeconds(-45) && row.ExpiresUtc > now)
            .OrderByDescending(row => row.EndUtc).Take(8).OrderBy(row => row.StartUtc).ToArray(), token);
        if (transcript.Length == 0 || !_screenFrameVerified || _screenWindowTarget != frame.Target ||
            !IsCurrentScreenSource(monitor, app))
            return empty;
        return empty with { Moment = moment, AppId = app, CaptureSessionId = session, Transcript = transcript };
    }

    private void ShowScreenReply(string question, string reply)
    {
        _demo.RecordReply(question, reply);
        _panel?.SetQuestionStatus(QuestionUiState.FollowUp, "Ask another question, or collapse Hearly.");
        _panel?.RevealLatestTurn();
    }

    private void CancelScreenQuestion()
    {
        _answerNarrator.Stop();
        var current = _screenQuestion;
        _screenQuestion = null;
        if (current is null) return;
        current.Cancel();
        _pushToTalk?.SetCancelEnabled(false);
    }
}
