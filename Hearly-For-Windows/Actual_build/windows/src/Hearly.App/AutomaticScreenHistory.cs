using Timer = System.Threading.Timer;

using System.IO;
using System.Diagnostics;
using Hearly.Listen;

namespace Hearly.App;

internal sealed class AutomaticScreenHistory : IDisposable
{
    internal static TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(5);
    internal static TimeSpan ArchiveRetention { get; } = TimeSpan.FromHours(24);
    private static readonly TimeSpan PendingLifetime = TimeSpan.FromSeconds(45);
    private const long ArchiveLimit = 256L * 1024 * 1024;
    private ScreenFrameArchive? _archive;
    private readonly Func<DateTimeOffset> _clock;
    private readonly long _maxBytes;
    private readonly object _gate = new();
    private readonly LinkedList<Entry> _frames = [];
    private readonly ScreenFrameChanges _changes = new();
    private readonly Timer _expiry;
    private long _bytes;
    private bool _disposed;

    internal AutomaticScreenHistory(Func<DateTimeOffset> clock, long maxBytes)
    {
        _clock = clock;
        _maxBytes = maxBytes;
        _expiry = new Timer(_ => Purge(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    internal void EnableArchive(string directory, long limit = ArchiveLimit)
    {
        lock (_gate)
        {
            _archive = new ScreenFrameArchive(directory, limit, _clock() - ArchiveRetention);
            ScheduleExpiry();
        }
    }

    internal bool IsLowOnArchiveSpace => _archive?.IsLowOnSpace == true;

    internal bool Keep(AutomaticScreenObservation info, WindowFrame frame, CancellationToken cancellation = default,
        bool awaitingTranscript = false)
    {
        lock (_gate)
        {
            if (_disposed || cancellation.IsCancellationRequested) return false;
            PurgeLocked();
            var pixels = frame.Pixels;
            if (pixels.Length == 0 || pixels.Length > _maxBytes || info.CapturedAt + Lifetime <= _clock()) return false;
            if (!IsUseful(info, pixels.Span, frame.CheckedAt)) return false;

            if (!awaitingTranscript && _archive is not null && !_archive.Save(info, pixels.Span)) return false;
            PurgeLocked();
            while (_bytes + pixels.Length > _maxBytes) Remove(_frames.First!);
            var owned = pixels.ToArray();
            _frames.AddLast(new Entry(info, owned) { AwaitingTranscript = awaitingTranscript });
            _bytes += owned.Length;
            ScheduleExpiry();
            return true;
        }
    }

    private bool IsUseful(AutomaticScreenObservation current, ReadOnlySpan<byte> pixels, DateTimeOffset checkedAt)
    {
        bool Matches(AutomaticScreenObservation other) => other.CaptureSessionId == current.CaptureSessionId &&
            other.Target == current.Target && other.Width == current.Width && other.Height == current.Height;

        var previous = _frames.LastOrDefault(entry => Matches(entry.Info));
        if (previous is not null)
            return _changes.IsUseful(previous.Info.FrameId, previous.Pixels, pixels, current.Width, current.Height, checkedAt);

        if (_archive is null) return true;
        var cutoff = _clock() - ArchiveRetention;
        var archived = _archive.Read(cutoff).LastOrDefault(Matches);
        if (archived is null || _archive.Load(archived.FrameId, cutoff, out var size) is not { } baseline) return true;
        byte[]? reduced = null;
        try
        {
            if (size != (current.Width, current.Height))
                reduced = ScreenFrameResize.Reduce(pixels, current.Width, current.Height, size.Width, size.Height);
            return _changes.IsUseful(archived.FrameId, baseline, reduced is null ? pixels : reduced,
                size.Width, size.Height, checkedAt);
        }
        finally
        {
            Array.Clear(baseline);
            if (reduced is not null) Array.Clear(reduced);
        }
    }

    internal IReadOnlyList<AutomaticScreenObservation> Confirm(IReadOnlyList<ScreenTranscriptInterval> intervals,
        CancellationToken cancellation)
    {
        lock (_gate)
        {
            if (_disposed || cancellation.IsCancellationRequested) return [];
            PurgeLocked();
            var confirmed = new List<AutomaticScreenObservation>();
            foreach (var entry in _frames)
            {
                if (cancellation.IsCancellationRequested) break;
                if (!entry.AwaitingTranscript || !intervals.Any(interval => interval.Covers(entry.Info))) continue;
                if (_archive is not null && !_archive.Save(entry.Info, entry.Pixels)) continue;
                entry.AwaitingTranscript = false;
                confirmed.Add(entry.Info);
            }
            ScheduleExpiry();
            return confirmed;
        }
    }

    internal void DiscardPending()
    {
        lock (_gate)
        {
            if (_disposed) return;
            for (var node = _frames.First; node is not null;)
            {
                var next = node.Next;
                if (node.Value.AwaitingTranscript) Remove(node);
                node = next;
            }
            ScheduleExpiry();
        }
    }

    internal IReadOnlyList<AutomaticScreenObservation> Read()
    {
        lock (_gate)
        {
            PurgeLocked();
            return _archive?.Read(_clock() - ArchiveRetention) ?? _frames.Where(entry => !entry.AwaitingTranscript).Select(entry => entry.Info).ToArray();
        }
    }

    internal T? WithPixels<T>(Guid frameId, Func<ReadOnlyMemory<byte>, int, int, T> read) where T : class
    {
        lock (_gate)
        {
            PurgeLocked();
            var entry = _frames.FirstOrDefault(frame => !frame.AwaitingTranscript && frame.Info.FrameId == frameId);
            if (entry is not null) return read(entry.Pixels, entry.Info.Width, entry.Info.Height);
            if (_archive is null || _archive.Load(frameId, _clock() - ArchiveRetention, out var size) is not { } restored)
                return null;
            try { return read(restored, size.Width, size.Height); }
            finally { Array.Clear(restored); }
        }
    }

    internal bool ContainsSavedFrame(Guid frameId)
    {
        lock (_gate)
        {
            if (_disposed) return false;
            var now = _clock();
            if (_archive is not null) return _archive.Find(frameId, now - ArchiveRetention) is not null;
            return _frames.Any(entry => !entry.AwaitingTranscript &&
                entry.Info.FrameId == frameId && ExpiresAt(entry) > now);
        }
    }

    /// <summary>Bytes the frame takes on disk (compressed), or in memory when there is no archive.</summary>
    internal long? SizeOf(Guid frameId)
    {
        lock (_gate)
        {
            if (_archive?.SizeOf(frameId) is { } saved) return saved;
            return _frames.FirstOrDefault(entry => entry.Info.FrameId == frameId)?.Pixels.LongLength;
        }
    }

    /// <summary>Deletes one frame from memory and from the archive on disk (History's delete).</summary>
    internal bool Delete(Guid frameId)
    {
        lock (_gate)
        {
            if (_disposed) return false;
            for (var node = _frames.First; node is not null; node = node.Next)
            {
                if (node.Value.Info.FrameId != frameId) continue;
                Remove(node);
                break;
            }
            bool removed = _archive?.Delete(frameId) ?? true;
            ScheduleExpiry();
            return removed;
        }
    }

    /// <summary>Deletes every frame, in memory and on disk (History's clear all). False if a file stayed.</summary>
    internal bool DeleteAll()
    {
        lock (_gate)
        {
            if (_disposed) return false;
            while (_frames.First is { } node) Remove(node);
            bool removed = _archive?.DeleteAll() ?? true;
            ScheduleExpiry();
            return removed;
        }
    }

    internal WindowFrame? Copy(Guid frameId)
    {
        lock (_gate)
        {
            PurgeLocked();
            var entry = _frames.FirstOrDefault(frame => !frame.AwaitingTranscript && frame.Info.FrameId == frameId);
            var cutoff = _clock() - ArchiveRetention;
            var info = entry?.Info ?? _archive?.Find(frameId, cutoff);
            if (info is null) return null;
            var size = (Width: info.Width, Height: info.Height);
            var pixels = entry?.Pixels.ToArray() ?? _archive?.Load(frameId, cutoff, out size);
            if (pixels is null) return null;
            var frame = new WindowFrame(info.Target, size.Width, size.Height, info.CapturedAt, pixels, frameId);
            var expires = info.CapturedAt + (_archive is null ? Lifetime : ArchiveRetention);
            var ramDeadline = _clock() + Lifetime;
            if (frame.ArmExpiryUntil(_clock, expires < ramDeadline ? expires : ramDeadline)) return frame;
            frame.Dispose();
            return null;
        }
    }

    internal void Purge()
    {
        lock (_gate)
        {
            if (_disposed) return;
            PurgeLocked();
            ScheduleExpiry();
        }
    }

    private void PurgeLocked()
    {
        var now = _clock();
        _archive?.Purge(now - ArchiveRetention);

        for (var node = _frames.First; node is not null;)
        {
            var next = node.Next;
            var entry = node.Value;
            if (ExpiresAt(entry) <= now || (!entry.AwaitingTranscript && _archive?.Contains(entry.Info.FrameId) == false))
                Remove(node);
            node = next;
        }
    }

    private static DateTimeOffset ExpiresAt(Entry entry) =>
        entry.Info.CapturedAt + (entry.AwaitingTranscript ? PendingLifetime : Lifetime);

    private void ScheduleExpiry()
    {
        var due = _frames.Count == 0 ? (_archive is null ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(30)) :
            _frames.Min(ExpiresAt) - _clock();
        if (_archive is not null && due > TimeSpan.FromSeconds(30)) due = TimeSpan.FromSeconds(30);
        if (_frames.Count != 0 && due < TimeSpan.FromMilliseconds(1)) due = TimeSpan.FromMilliseconds(1);
        _expiry.Change(due, Timeout.InfiniteTimeSpan);
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        _bytes -= node.Value.Pixels.Length;
        Array.Clear(node.Value.Pixels);
        _frames.Remove(node);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _expiry.Dispose();
            while (_frames.First is { } node) Remove(node);
        }
    }

    private sealed record Entry(AutomaticScreenObservation Info, byte[] Pixels)
    {
        internal bool AwaitingTranscript { get; set; }
    }
}

public partial class App
{
    private readonly AutomaticScreenHistory _automaticScreenHistory = new(
        ScreenExpiryNow, 64L * 1024 * 1024);
    private ScreenTextIndex? _screenTextIndex;
    private ScreenOcrPipeline? _screenOcr;

    private static DateTimeOffset ScreenUtcNow() =>
        CaptureClock.FromQpcTicks(Stopwatch.GetElapsedTime(0).Ticks);
    private static DateTimeOffset ScreenExpiryNow()
    {
        var utc = DateTimeOffset.UtcNow;
        var capturedClock = ScreenUtcNow();
        return utc > capturedClock ? utc : capturedClock;
    }

    private void InitializeScreenHistory()
    {
        var data = _captureTestProfile ? CaptureAcceptanceDirectory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearly");
        try { _automaticScreenHistory.EnableArchive(Path.Combine(data, "ScreenFrames")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Hearly screenshot archive unavailable ({ex.HResult:x8}).");
        }
        _screenTextIndex = new ScreenTextIndex(Path.Combine(data, "ScreenText"), ScreenExpiryNow);
        _screenOcr = new ScreenOcrPipeline(_automaticScreenHistory, _screenTextIndex, ScreenExpiryNow);
    }

    private void DisposeScreenHistory()
    {
        _screenOcr?.Dispose();
        _automaticScreenHistory.Dispose();
    }

    internal IReadOnlyList<AutomaticScreenObservation> ReadAutomaticScreenHistory() => _automaticScreenHistory.Read();
}

