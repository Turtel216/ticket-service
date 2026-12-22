using System.Data.Common;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Infrastructure.Background;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Events;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Background;

/// <summary>
/// The loop around the sweep, in the API host as it ships: one sweep at startup, one per interval on the
/// injected clock, and a failed sweep never ends it.
/// </summary>
public sealed class HoldExpiryServiceTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(15);

    private readonly LogRecorder<HoldExpiryService> _log = new();

    [Fact]
    public async Task Holds_that_lapsed_while_the_api_was_down_are_swept_at_startup()
    {
        await HoldOneSeatAsync();
        Time.SetUtcNow(Now + Policy.Duration);

        await using var api = StartSweeping();

        var swept = await _log.NextAsync(Ct);
        swept.Event.ShouldBe("SweepCompleted");
        swept.Level.ShouldBe(LogLevel.Information);
        swept.Message.ShouldStartWith("Sweep released 1 seats and expired 1 holds");
        await ShouldBeSweptAsync();
    }

    [Fact]
    public async Task A_hold_that_lapses_later_is_swept_at_the_next_tick()
    {
        await HoldOneSeatAsync();
        Time.SetUtcNow(Now + Policy.Duration - _interval);
        await using var api = StartSweeping();
        (await _log.NextAsync(Ct)).Level.ShouldBe(LogLevel.Debug, "a sweep that changes nothing is not news");

        Time.Advance(_interval);

        (await _log.NextAsync(Ct)).Level.ShouldBe(LogLevel.Information);
        await ShouldBeSweptAsync();
    }

    public static TheoryData<Exception> Failures =>
        [new TimeoutException("The database did not answer."), new OperationCanceledException("A call gave up, not the host.")];

    [Theory]
    [MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public async Task A_failed_sweep_is_logged_and_the_next_one_runs(Exception failure)
    {
        await HoldOneSeatAsync();
        Time.SetUtcNow(Now + Policy.Duration);
        await using var api = StartSweeping(new FailFirstTransaction(failure));

        var failed = await _log.NextAsync(Ct);
        failed.Event.ShouldBe("SweepFailed");
        failed.Level.ShouldBe(LogLevel.Error);
        failed.Exception.ShouldBeSameAs(failure);

        Time.Advance(_interval);

        (await _log.NextAsync(Ct)).Event.ShouldBe("SweepCompleted");
        await ShouldBeSweptAsync();
    }

    /// <summary>Starts an API host with its background sweep on. Disposing it stops the sweep.</summary>
    private ApiFactory StartSweeping(params IInterceptor[] interceptors)
    {
        var api = new ApiFactory(Postgres.ConnectionString, Time, sweepInBackground: true);
        _ = api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
                .AddSingleton<ILogger<HoldExpiryService>>(_log)
                .ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptors))))
            .Services;
        return api;
    }

    private async Task HoldOneSeatAsync()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id], at: Now);
    }

    private async Task ShouldBeSweptAsync()
    {
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Expired);
        (await db.Seats.SingleAsync(Ct)).Status.ShouldBe(SeatStatus.Available);
    }

    /// <summary>Stands in for a database that is unreachable for a moment.</summary>
    private sealed class FailFirstTransaction(Exception failure) : DbTransactionInterceptor
    {
        private int _failed;

        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default) =>
            Interlocked.Exchange(ref _failed, 1) == 0
                ? throw failure
                : ValueTask.FromResult(result);
    }
}
