using System.Diagnostics;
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

    private async void BeginScreenQuestion(string question, bool explicitScreen, QuestionInput input)
    {
        CancelScreenQuestion();
        using var operation = new CancellationTokenSource();
        _screenQuestion = operation;
        _demo.Cancel();
        _panel?.OpenQuestionComposer(input.Foreground, focus: false);
        _panel?.SetVoiceMode(false);
        _panel?.SetQuestionStatus(QuestionUiState.Thinking, "Preparing your answer.");
        _pushToTalk?.SetCancelEnabled(true);
        var frames = new List<ScreenModelImage>();
        try
        {
            var models = _questionModels ?? new ScreenQuestionModels(ScreenQuestionHttp, ApiCredentials.Get("OPENAI_API_KEY"));
            var currentPath = CurrentQuestionEvidence.Route(question, explicitScreen, input.Monitor is not null || input.AmbiguousPlayback);
            CurrentQuestionEvidence? current = null;
            var previous = QuestionRetrieval.NeedsSubject(question) ? _previousQuestion : null;
            _previousQuestion = null;
            if (currentPath is null && QuestionRetrieval.NeedsSubject(question) && previous is null)
            {
                ShowScreenReply(question, "What would you like me to explain? You can name a topic, an earlier moment, or the current screen.");
                return;
            }
            QuestionEvidence retrieved;
            if (currentPath is { } path)
            {
                current = await ReadCurrentQuestionAsync(question, path, explicitScreen, input, models.Configured, operation.Token);
                if (current.Screenshot.Image is { } image) frames.Add(image);
                var context = ScreenEvidence.Missing(input.Cutoff) with
                {
                    AppId = current.Source?.AppId ?? "",
                    CaptureSessionId = current.Source?.SessionId ?? Guid.Empty,
                    Transcript = current.Transcript.Spans
                };
                retrieved = new(path, context, current.Transcript.State == "ambiguous" ?
                    "Which lecture or meeting did you mean? Select its source and ask again." : null);
                WakeLog.Write($"current evidence request={input.Id:N} readyMs={Stopwatch.GetElapsedTime(input.Began).TotalMilliseconds:F0} transcript={current.Transcript.State} screenshot={current.Screenshot.State} spans={current.Transcript.Spans.Length} imageBytes={current.Screenshot.Image?.PreparedPng?.Length ?? 0}");
            }
            else retrieved = await RetrieveQuestionAsync(previous?.Topic ?? question, input.Foreground, operation.Token, previous);
            var evidence = retrieved.Sources;
            operation.Token.ThrowIfCancellationRequested();
            if (retrieved.Clarification is { } message)
            {
                ShowScreenReply(question, message);
                return;
            }
            var currentGap = current is null ? null : DescribeCurrentGap(current);
            if (current is not null && frames.Count == 0 && evidence.Transcript.Count == 0)
            {
                ShowScreenReply(question, currentGap ?? "No current source evidence is available for this question.");
                return;
            }

            bool upload = _settings.AllowVisualUploads;
            if (current is null && upload && models.Configured)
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

            string? gap = current is not null ? currentGap : retrieved.Path != EvidencePath.ScreenshotAndTranscript ? null : evidence.VisualState == VisualEvidenceState.ImageExpired ? "The historical images have expired." :
                !upload ? "Image uploads are off in Privacy settings." :
                !models.Configured ? "The Sol answer provider is unavailable." :
                frames.Count == 0 ? "Screen context is unavailable for this question." : null;
            if (!upload || !models.Configured)
            {
                foreach (var image in frames) image.Dispose();
                frames.Clear();
                if (current?.Screenshot.Image is not null)
                {
                    current = current with { Screenshot = new("unavailable", upload ? "provider_unavailable" : "blocked") };
                    gap = DescribeCurrentGap(current);
                }
            }

            if (current is null && evidence.AppId.Length > 0 && _capturePermissions?.Allows(evidence.AppId) != true)
            {
                ShowScreenReply(question, "Capture permission for that source has changed.");
                return;
            }
            string? answer = await models.AnswerAsync(question, frames, evidence.Transcript, evidence.ScreenText,
                operation.Token, retrieved.Path == EvidencePath.QuestionOnly, previous?.Topic, current);
            if (operation.IsCancellationRequested || !ReferenceEquals(_screenQuestion, operation)) return;
            if (string.IsNullOrWhiteSpace(answer) && evidence.Transcript.Count > 0)
                answer = "Retrieved transcript excerpts:" + Environment.NewLine + string.Join(Environment.NewLine,
                    evidence.Transcript.Select(row => $"[{row.StartUtc.ToLocalTime():HH:mm:ss}] {row.Text}"));
            if (!explicitScreen && !string.IsNullOrWhiteSpace(answer))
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
            foreach (var image in frames) image.Dispose();
            if (ReferenceEquals(_screenQuestion, operation))
            {
                _screenQuestion = null;
                _pushToTalk?.SetCancelEnabled(false);
            }
        }
    }

    private static string? DescribeCurrentGap(CurrentQuestionEvidence evidence)
    {
        var screen = evidence.Screenshot.Reason switch
        {
            "blocked" => "Image uploads are off or the current screen is unavailable under capture settings.",
            "provider_unavailable" => "The answer provider is unavailable.",
            "ambiguous_source" => "Hearly couldn't identify a single current source window. Select the window and try again.",
            null => null,
            _ => "Hearly couldn't use the current screen."
        };
        var speech = evidence.Transcript.Reason switch
        {
            "asr_pending" => "The recent transcript is still catching up.",
            "coverage_gap" => "Some recent speech is missing from the transcript.",
            "no_speech" or "no_session" when evidence.Screenshot.Image is null => "No recent transcript is available.",
            _ => null
        };
        return screen is null ? speech : speech is null ? screen : $"{screen} {speech}";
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
