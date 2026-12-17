using Timer = System.Threading.Timer;

namespace Hearly.App;

internal sealed class WindowFrame(ScreenWindowTarget target, int width, int height, DateTimeOffset capturedAt,
    byte[] pixels, Guid? frameId = null, DateTimeOffset? checkedAt = null) : IDisposable
{
    private byte[]? _pixels = pixels;
    private Timer? _expiry;
    private Expiry? _deadline;
    internal Guid Id { get; } = frameId ?? Guid.NewGuid();
    internal ScreenWindowTarget Target { get; } = target;
    internal int Width { get; } = width;
    internal int Height { get; } = height;
    internal DateTimeOffset CapturedAt { get; } = capturedAt;
    internal DateTimeOffset CheckedAt { get; } = checkedAt ?? capturedAt;
    internal ReadOnlyMemory<byte> Pixels => ReadPixels() ?? throw new ObjectDisposedException(nameof(WindowFrame));
    internal bool HasPixels => ReadPixels() is not null;

    private byte[]? ReadPixels()
    {
        var deadline = Volatile.Read(ref _deadline);
        if (deadline is not null && deadline.Time <= deadline.Clock()) Dispose();
        return Volatile.Read(ref _pixels);
    }

    internal bool ArmExpiry(Func<DateTimeOffset> clock, TimeSpan lifetime) =>
        ArmExpiryUntil(clock, CapturedAt + lifetime);

    internal bool ArmExpiryUntil(Func<DateTimeOffset> clock, DateTimeOffset expiresAt)
    {
        var deadline = new Expiry(expiresAt, clock);
        var due = deadline.Time - clock();
        Volatile.Write(ref _deadline, deadline);
        if (due <= TimeSpan.Zero)
        {
            Dispose();
            return false;
        }
        var timer = new Timer(_ => Dispose(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (Interlocked.CompareExchange(ref _expiry, timer, null) is not null)
        {
            timer.Dispose();
            return HasPixels;
        }
        try { timer.Change(due, Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { return false; }
        return HasPixels;
    }

    private sealed record Expiry(DateTimeOffset Time, Func<DateTimeOffset> Clock);

    public void Dispose()
    {
        Interlocked.Exchange(ref _expiry, null)?.Dispose();
        var owned = Interlocked.Exchange(ref _pixels, null);
        if (owned is not null) Array.Clear(owned);
    }
}
