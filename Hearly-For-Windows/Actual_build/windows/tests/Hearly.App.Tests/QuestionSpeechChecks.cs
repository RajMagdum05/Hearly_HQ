using Hearly.App;
using Hearly.Audio;

internal static class QuestionSpeechChecks
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }

    internal static async Task RunAsync()
    {
        byte[] pcm = [1, 0, 2, 0];
        var transcriber = new FakeProvider((audio, token) =>
        {
            Check(audio.Span.SequenceEqual(new byte[] { 1, 0, 2, 0 }), "Question audio reaches the transcription provider");
            return Task.FromResult("Explain binary search");
        });
        string text = await QuestionSpeechOperation.RunAsync(transcriber, pcm, CancellationToken.None);
        Check(text == "Explain binary search" && pcm.All(b => b == 0), "Actual transcript returned and submitted audio cleared");
        var flow = new DemoQuestionFlow();
        flow.Begin(text);
        flow.Advance();
        Check(flow.History.Count == 1 && flow.History[0].Question == text &&
            flow.History[0].Reply.StartsWith("Demo response:"), "Actual transcription flows into labeled demo conversation");

        byte[] failed = [1, 0];
        var failure = new FakeProvider((_, _) => throw new TranscriptionException("fixture failure"));
        try { await QuestionSpeechOperation.RunAsync(failure, failed, CancellationToken.None); throw new InvalidOperationException("Expected failure"); }
        catch (TranscriptionException) { }
        Check(failed.All(b => b == 0), "Microphone buffer cleared on provider failure");

        using var cts = new CancellationTokenSource();
        byte[] stale = [1, 0];
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new FakeProvider((_, _) => { entered.SetResult(); return completion.Task; });
        var pending = QuestionSpeechOperation.RunAsync(slow, stale, cts.Token);
        await entered.Task;
        cts.Cancel();
        completion.SetResult("Stale transcript");
        try { await pending; throw new InvalidOperationException("Expected cancellation"); }
        catch (OperationCanceledException) { }
        Check(stale.All(b => b == 0) && pending.IsCanceled, "Late transcript rejected and audio cleared after cancellation");
        byte[] unused = [3, 0];
        var never = new FakeProvider((_, _) => throw new InvalidOperationException("Provider should not be called"));
        try { await QuestionSpeechOperation.RunAsync(never, unused, cts.Token); throw new InvalidOperationException("Expected cancellation"); }
        catch (OperationCanceledException) { }
        Check(unused.All(b => b == 0), "Pre-cancelled question clears audio without a provider call");
    }

    private sealed class FakeProvider(Func<ReadOnlyMemory<byte>, CancellationToken, Task<string>> transcribe) : IAudioTranscriber
    {
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken = default)
            => transcribe(pcm, cancellationToken);
    }
}
