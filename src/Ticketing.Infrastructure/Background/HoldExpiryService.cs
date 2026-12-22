using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ticketing.Infrastructure.Configuration;

namespace Ticketing.Infrastructure.Background;

/// <summary>
/// Runs a sweep at startup and then once per interval. The loop only keeps time and
/// logs, the work is in HoldExpirySweeper.
/// </summary>
internal sealed partial class HoldExpiryService(
    IServiceScopeFactory scopes, TimeProvider time, IOptions<ExpiryOptions> options, ILogger<HoldExpiryService> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Interval, time);
        do
        {
            await SweepAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SweepAsync(CancellationToken stoppingToken)
    {
        try
        {
            var started = time.GetTimestamp();

            // A new scope per sweep, so each one gets a fresh DbContext.
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<HoldExpirySweeper>().RunOnceAsync(stoppingToken);
            var elapsed = time.GetElapsedTime(started);

            LogSweepCompleted(
                result.ChangedNothing ? LogLevel.Debug : LogLevel.Information,
                result.SeatsReleased,
                result.HoldsExpired,
                elapsed.TotalMilliseconds);
        }
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
        {
            // An exception that leaves ExecuteAsync stops the host, and one bad sweep must not. The filter asks
            // for the token, not the exception type, because a timeout can surface as a cancellation too.
            LogSweepFailed(e);
        }
    }

    [LoggerMessage(
        EventName = "SweepCompleted",
        Message = "Sweep released {SeatsReleased} seats and expired {HoldsExpired} holds in {ElapsedMs} ms")]
    private partial void LogSweepCompleted(LogLevel level, int seatsReleased, int holdsExpired, double elapsedMs);

    [LoggerMessage(EventName = "SweepFailed", Level = LogLevel.Error, Message = "Sweep failed; the next one runs as planned")]
    private partial void LogSweepFailed(Exception exception);
}
