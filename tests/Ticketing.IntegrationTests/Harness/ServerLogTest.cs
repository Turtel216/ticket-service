using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Ticketing.Infrastructure.Persistence;

namespace Ticketing.IntegrationTests.Harness;

/// <summary>
/// Shows that a deadlock in the API does reach the log recorder, so a race test that finds none there has
/// proved something.
/// </summary>
public sealed class ServerLogTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    // PostgreSQL looks for deadlocks after one second. If it finds none here, fail instead of hanging the run.
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_save_that_deadlocks_is_found_in_the_log()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var (first, second) = (seeded.Seats[0].Id, seeded.Seats[1].Id);
        var log = new ServerLog();
        var host = Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILogEventSink>(log))).Services;
        await using var oneScope = host.CreateAsyncScope();
        await using var otherScope = host.CreateAsyncScope();
        var one = await LockSeatAsync(oneScope, first);
        var other = await LockSeatAsync(otherScope, second);

        // Each now wants the seat the other has locked.
        var failures = await Race.RunAsync(
                () => Record.ExceptionAsync(() => WriteSeatAsync(one, second)).AsTask(),
                () => Record.ExceptionAsync(() => WriteSeatAsync(other, first)).AsTask())
            .WaitAsync(_patience, Ct);

        failures.OfType<Exception>().ShouldHaveSingleItem("PostgreSQL fails one side to let the other go on");
        log.Deadlocks.ShouldNotBeEmpty();
    }

    /// <summary>Opens a transaction that holds the seat's row lock until it ends.</summary>
    private static async Task<AppDbContext> LockSeatAsync(AsyncServiceScope scope, Guid seatId)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // A savepoint would keep this lock after a failed save, and the other side would wait forever.
        db.Database.AutoSavepointsEnabled = false;
        await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM seats WHERE id = {seatId} FOR UPDATE", Ct);
        return db;
    }

    /// <summary>Writes the seat back unchanged, which still needs its row lock.</summary>
    private static async Task WriteSeatAsync(AppDbContext db, Guid seatId)
    {
        var seat = await db.Seats.SingleAsync(s => s.Id == seatId, Ct);
        db.Entry(seat).Property(static s => s.Status).IsModified = true;
        await db.SaveChangesAsync(Ct);
    }
}
