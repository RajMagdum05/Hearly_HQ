using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Channels;
using Hearly.Audio;
using Hearly.Listen;

namespace Hearly.App;

/// <summary>One bounded queue and one STT worker. Only created with an explicitly configured provider.</summary>
internal sealed class BackgroundTranscriptPipeline : IAsyncDisposable
{
    private readonly Channel<PlaybackChunk> _queue = Channel.CreateBounded<PlaybackChunk>(
        new BoundedChannelOptions(8) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private int _dropped, _failed, _saved, _processed;
    private readonly object _enqueueGate = new();
    private readonly object _saveGate = new();
    private bool _gapOnEnqueue;

    internal int Processed => Volatile.Read(ref _processed);

    internal int Saved => Volatile.Read(ref _saved);
    private SavedPlaybackTranscript? _latestSaved;
    private readonly ConcurrentQueue<ScreenTranscriptInterval> _screenIntervals = new();
    internal bool HasScreenIntervals => !_screenIntervals.IsEmpty;
    internal CancellationToken StopToken => _stop.Token;

    internal List<ScreenTranscriptInterval> TakeScreenIntervals()
    {
        var intervals = new List<ScreenTranscriptInterval>();
        while (intervals.Count < 32 && _screenIntervals.TryDequeue(out var interval)) intervals.Add(interval);
        return intervals;
    }
    internal SavedPlaybackTranscript? LatestSaved => Volatile.Read(ref _latestSaved);
    internal PlaybackChunkProgress? LatestQueued => Volatile.Read(ref _latestQueued);
    internal PlaybackChunkProgress? LatestProcessed => Volatile.Read(ref _latestProcessed);
    internal PlaybackChunkProgress? LatestFinished => Volatile.Read(ref _latestFinished);
    private PlaybackChunkProgress? _latestQueued, _latestProcessed, _latestFinished;
    internal int Dropped => Volatile.Read(ref _dropped);
    private string? _lastFailure;
    internal string? LastFailure => Volatile.Read(ref _lastFailure);

    internal int Failed => Volatile.Read(ref _failed);

    internal BackgroundTranscriptPipeline(IRoutedTranscriber provider, LocalTranscriptStore store, string? appId = null)
        : this(() => provider, store, ownsProvider: false, appId) { }

    internal BackgroundTranscriptPipeline(Func<IRoutedTranscriber> createProvider, LocalTranscriptStore store)
        : this(createProvider, store, ownsProvider: true) { }

    private BackgroundTranscriptPipeline(Func<IRoutedTranscriber> createProvider, LocalTranscriptStore store, bool ownsProvider, string? appId = null)
    {
        _worker = Task.Run(async () =>
        {
            // The model loads on the worker only when the first chunk arrives.
            var provider = new Lazy<IRoutedTranscriber>(createProvider);
            bool missingAudio = false;
            TranscriptChunk? previous = null;
            try
            {
                await foreach (var chunk in _queue.Reader.ReadAllAsync(_stop.Token))
                {
                    try
                    {
                        if ((chunk.GapBefore || missingAudio || previous?.CaptureSessionId != chunk.CaptureSessionId)
                            && provider.Value is FasterWhisperTranscriber local)
                            local.ResetPlaybackContext();
                        RoutedTranscript result;
                        try { result = await provider.Value.TranscribeRoutedAsync(chunk.Pcm, _stop.Token).ConfigureAwait(false); }
                        catch (Exception ex) when (ex is System.IO.IOException or TranscriptionException and not LanguageRejectedException)
                        {   // A transient worker failure (e.g. the PC ran out of memory) gets one more try before the chunk is given up.
                            await Task.Delay(1500, _stop.Token).ConfigureAwait(false);
                            result = await provider.Value.TranscribeRoutedAsync(chunk.Pcm, _stop.Token).ConfigureAwait(false);
                        }
                        chunk.Dispose(); // Release samples before writing any text to disk.
                        _stop.Token.ThrowIfCancellationRequested();
                        bool gap = missingAudio || chunk.GapBefore;
                        bool savedChunk = false;
                        var duration = (chunk.EndUtc - chunk.StartUtc).TotalSeconds;
                        foreach (var segment in result.Segments)
                        {
                            if (!double.IsFinite(segment.Start) || !double.IsFinite(segment.End) || duration <= 0)
                                continue;
                            var start = chunk.StartUtc.AddSeconds(Math.Clamp(segment.Start, 0, duration));
                            var end = chunk.StartUtc.AddSeconds(Math.Clamp(segment.End, 0, duration));
                            var text = segment.Text.Trim();
                            if (end <= start || text.Length == 0) continue;
                            if (!gap && previous is not null && previous.CaptureSessionId == chunk.CaptureSessionId
                                && previous.Source == chunk.Source && start < previous.EndUtc)
                            {
                                if (end <= previous.EndUtc) continue;
                                start = previous.EndUtc;
                                text = RemoveRepeatedPrefix(previous.Text, text);
                                if (text.Length == 0) continue;
                            }
                            var row = new TranscriptChunk(Guid.NewGuid(), chunk.Source, start, end, text)
                            {
                                Language = result.Language, Confidence = result.Confidence, Model = result.Model,
                                CaptureSessionId = chunk.CaptureSessionId, CaptureAppId = appId,
                                GapBefore = gap, Interrupted = chunk.Interrupted
                            };
                            bool saved;
                            lock (_saveGate)
                            {
                                _stop.Token.ThrowIfCancellationRequested();
                                saved = store.Save(row);
                            }
                            if (saved)
                            {
                                savedChunk = true;
                                previous = row;
                                gap = false;
                                Volatile.Write(ref _latestSaved, new SavedPlaybackTranscript(row, Environment.TickCount64));
                                Interlocked.Increment(ref _saved);
                                if (appId is not null) Hearly.Retrieval.LocalSemanticSearch.Queue(row);
                            }
                        }
                        if (savedChunk && appId is not null)
                        {
                            _screenIntervals.Enqueue(new(chunk.CaptureSessionId, chunk.StartUtc, chunk.EndUtc));
                            while (_screenIntervals.Count > 32) _screenIntervals.TryDequeue(out _);
                        }
                        missingAudio = gap || result.Segments.Length == 0;
                        Volatile.Write(ref _latestProcessed, new(chunk.CaptureSessionId, chunk.EndUtc));
                    }
                    catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
                    catch (Exception ex)
                    {
                        Volatile.Write(ref _lastFailure, ex is LanguageRejectedException
                            ? ex.Message + ". Choose Speech language in the tray."
                            : "Local transcription failed. Check the runtime, models and available memory.");
                        missingAudio = true;
                        Interlocked.Increment(ref _failed);
                    }
                    finally
                    {
                        Volatile.Write(ref _latestFinished, new(chunk.CaptureSessionId, chunk.EndUtc));
                        chunk.Dispose();
                        Interlocked.Increment(ref _processed);
                    }
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
            finally
            {
                while (_queue.Reader.TryRead(out var chunk)) chunk.Dispose();
                if (ownsProvider && provider.IsValueCreated && provider.Value is IDisposable disposable)
                    disposable.Dispose();
            }
        });
    }

    private static string RemoveRepeatedPrefix(string previous, string next)
    {
        var left = previous.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var right = next.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        for (int shared = Math.Min(left.Length, right.Length); shared > 0; shared--)
        {
            if (left.TakeLast(shared).SequenceEqual(right.Take(shared), StringComparer.OrdinalIgnoreCase))
                return string.Join(" ", right.Skip(shared));
        }
        return next;
    }

    internal void Enqueue(PlaybackChunk chunk)
    {
        lock (_enqueueGate)
        {
            if (_gapOnEnqueue) chunk = chunk with { GapBefore = true };
            if (_queue.Writer.TryWrite(chunk))
            {
                Volatile.Write(ref _latestQueued, new(chunk.CaptureSessionId, chunk.EndUtc));
                _gapOnEnqueue = false;
                return;
            }
            chunk.Dispose();
            _gapOnEnqueue = true;
            Interlocked.Increment(ref _dropped);
        }
    }

    internal void Cancel()
    {
        lock (_saveGate)
        {
            _queue.Writer.TryComplete();
            _stop.Cancel();
        }
    }

    public async ValueTask DisposeAsync()
    {
        Cancel();
        await _worker.ConfigureAwait(false);
        _stop.Dispose();
    }
}

internal sealed record PlaybackChunkProgress(Guid Session, DateTimeOffset EndUtc);

internal sealed record SavedPlaybackTranscript(TranscriptChunk Row, long SavedAtTick)
{
    // A second sample can confirm a stable edit. Old STT results can describe a different screen.
    internal bool AllowsScreen(Guid session, string appId, DateTimeOffset now, long tick) =>
        Matches(session, appId) && tick - SavedAtTick is >= 0 and < 3000 && now - Row.EndUtc < TimeSpan.FromSeconds(10);

    internal bool CanSampleOngoingSpeech(Guid session, string appId, SpeechActivitySnapshot? speech, long tick) =>
        Matches(session, appId) && tick - SavedAtTick is >= 0 and < PlaybackSpeechAnalysis.ChunkMaxMs + 15000 &&
        speech is { Ready: true, InSpeech: true } sample && tick - sample.LastAnalyzedTick is >= 0 and < 1500;

    private bool Matches(Guid session, string appId) => Row.CaptureSessionId == session &&
        string.Equals(Row.CaptureAppId, appId, StringComparison.OrdinalIgnoreCase);
}

internal sealed record ScreenTranscriptInterval(Guid Session, DateTimeOffset Start, DateTimeOffset End)
{
    internal bool Covers(AutomaticScreenObservation frame) =>
        Session == frame.CaptureSessionId && frame.CapturedAt >= Start && frame.CapturedAt <= End;
}
