using System.Diagnostics;

namespace Hearly.Listen;

public static class CaptureClock
{
    private static readonly DateTimeOffset QpcUtcOrigin = DateTimeOffset.UtcNow - Stopwatch.GetElapsedTime(0);
    public static DateTimeOffset FromQpcTicks(long qpcTicks) => QpcUtcOrigin.AddTicks(qpcTicks);
}
