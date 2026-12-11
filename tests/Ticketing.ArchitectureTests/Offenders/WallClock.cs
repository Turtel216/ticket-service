using System.Diagnostics;

// Deliberate violations: the rule tests show that each rule finds these and passes the clean types.
namespace Ticketing.ArchitectureTests.Offenders.WallClock;

public static class ReadsDateTimeUtcNow
{
    public static DateTime Now() => DateTime.UtcNow;
}

public static class ReadsDateTimeOffsetNow
{
    public static DateTimeOffset Now() => DateTimeOffset.Now;
}

public static class TimesWithAStopwatch
{
    public static long Ticks() => Stopwatch.GetTimestamp();
}

public static class ReadsTheClockInALambda
{
    public static Func<DateTimeOffset> Clock() => static () => DateTimeOffset.UtcNow;
}

public static class ReadsTheClockAfterAwait
{
    public static async Task<DateTime> NowAsync()
    {
        await Task.Yield();
        return DateTime.Today;
    }
}

public static class AsksTimeProvider
{
    public static DateTimeOffset Now(TimeProvider time) => time.GetUtcNow();
}
