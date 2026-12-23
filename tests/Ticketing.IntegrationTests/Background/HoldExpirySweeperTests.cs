using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Infrastructure.Background;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Events;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Background;

/// <summary>
/// One sweep, called directly, it writes down what the availability rule already says about lapsed seats and
/// holds, and touches nothing else.
/// </summary>
public sealed class HoldExpirySweeperTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    // A sweep never waits for a lock. If one ever does, fail instead of hanging the run.
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private static DateTimeOffset HoldsExpire => Now + Policy.Duration;

    [Fact]
    public async Task A_lapsed_hold_expires_and_its_seats_are_released()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id, seeded.Seats[1].Id], at: Now);
        Time.SetUtcNow(HoldsExpire);

        var result = await SweepAsync();

        result.ShouldBe(new SweepResult(SeatsReleased: 2, HoldsExpired: 1));
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Expired);
        (await db.Seats.ToListAsync(Ct))
            .ShouldAllBe(static s => s.Status == SeatStatus.Available && s.HoldId == null && s.HeldUntil == null);
    }

    [Fact]
    public async Task A_hold_with_time_left_keeps_its_seats()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id], at: Now);
        Time.SetUtcNow(HoldsExpire - TimeSpan.FromSeconds(1));

        var result = await SweepAsync();

        result.ChangedNothing.ShouldBeTrue();
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Active);
        (await db.Seats.SingleAsync(Ct)).Status.ShouldBe(SeatStatus.Held);
    }

    [Fact]
    public async Task A_hold_in_checkout_keeps_its_seats_past_its_expiry()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id], at: Now);
        await BeginCheckoutAsync(at: HoldsExpire - TimeSpan.FromSeconds(1));
        Time.SetUtcNow(HoldsExpire + TimeSpan.FromMinutes(1));

        var result = await SweepAsync();

        result.ChangedNothing.ShouldBeTrue();
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Confirming);
        (await db.Seats.SingleAsync(Ct)).Status.ShouldBe(SeatStatus.Held);
    }

    [Fact]
    public async Task Sold_seats_stay_sold()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        await Postgres.SellAsync(seeded.Event.Id, [seeded.Seats[0].Id], at: Now);
        Time.SetUtcNow(HoldsExpire + TimeSpan.FromDays(1));

        var result = await SweepAsync();

        result.ChangedNothing.ShouldBeTrue();
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(Ct)).Status.ShouldBe(SeatStatus.Sold);
    }

    [Fact]
    public async Task A_seat_held_again_before_the_sweep_stays_with_its_new_hold()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id], at: Now);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id], at: HoldsExpire);
        Time.SetUtcNow(HoldsExpire);

        var result = await SweepAsync();

        result.ShouldBe(new SweepResult(SeatsReleased: 0, HoldsExpired: 1));
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(Ct)).HoldId
            .ShouldBe((await db.Holds.SingleAsync(static h => h.Status == HoldStatus.Active, Ct)).Id);
    }

    [Fact]
    public async Task A_seat_being_held_again_during_the_sweep_stays_with_its_new_hold()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var (contested, other) = (seeded.Seats[0].Id, seeded.Seats[1].Id);
        await Postgres.HoldAsync(seeded.Event.Id, [contested, other], at: Now);
        Time.SetUtcNow(HoldsExpire);

        // The rival has written its hold but not committed it when the sweep comes by.
        await using var rival = CreateDbContext();
        await using var uncommitted = await rival.Database.BeginTransactionAsync(Ct);
        var newHold = await HoldAgainAsync(rival, seeded, contested);

        var result = await SweepAsync().WaitAsync(_patience, Ct);
        await uncommitted.CommitAsync(Ct);

        result.ShouldBe(new SweepResult(SeatsReleased: 1, HoldsExpired: 1));
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(s => s.Id == contested, Ct)).HoldId.ShouldBe(newHold);
        (await db.Seats.SingleAsync(s => s.Id == other, Ct)).Status.ShouldBe(SeatStatus.Available);
    }

    [Fact]
    public async Task A_sweep_changes_at_most_one_batch_and_the_next_one_continues()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        foreach (var seat in seeded.Seats)
        {
            await Postgres.HoldAsync(seeded.Event.Id, [seat.Id], at: Now);
        }

        Time.SetUtcNow(HoldsExpire);
        var host = Api.WithWebHostBuilder(static builder => builder.UseSetting("Expiry:BatchSize", "2")).Services;

        (await SweepAsync(host)).ShouldBe(new SweepResult(SeatsReleased: 2, HoldsExpired: 2));
        (await SweepAsync(host)).ShouldBe(new SweepResult(SeatsReleased: 1, HoldsExpired: 1));
        (await SweepAsync(host)).ChangedNothing.ShouldBeTrue();
    }

    [Fact]
    public async Task Sweeper_releases_and_is_safe_to_run_twice()
    {
        const int Holds = 20;
        var seeded = await SeedEventAsync(seatCount: 2 * Holds);
        foreach (var pair in seeded.Seats.Select(static seat => seat.Id).Chunk(2))
        {
            await Postgres.HoldAsync(seeded.Event.Id, pair, at: Now);
        }

        Time.SetUtcNow(HoldsExpire);

        var results = await Race.RunAsync(() => SweepAsync(), () => SweepAsync());

        results.Sum(static r => r.SeatsReleased).ShouldBe(2 * Holds, "no seat is released twice");
        results.Sum(static r => r.HoldsExpired).ShouldBe(Holds, "no hold expires twice");
        await using var db = CreateDbContext();
        (await db.Seats.ToListAsync(Ct)).ShouldAllBe(static s => s.Status == SeatStatus.Available);
        (await db.Holds.ToListAsync(Ct)).ShouldAllBe(static h => h.Status == HoldStatus.Expired);
    }

    /// <summary>Runs one sweep in a scope of its own, as the background service does.</summary>
    private async Task<SweepResult> SweepAsync(IServiceProvider? host = null)
    {
        await using var scope = (host ?? Api.Services).CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<HoldExpirySweeper>().RunOnceAsync(Ct);
    }

    /// <summary>Writes a new customer's hold on a lapsed seat, inside whatever transaction the context has open.</summary>
    private async Task<Guid> HoldAgainAsync(AppDbContext db, Seeded seeded, Guid seatId)
    {
        var seats = await db.Seats.Where(s => s.Id == seatId).ToListAsync(Ct);
        var customer = NewCustomer();
        var hold = Hold.Create(customer.Id, seeded.Event, seats, Policy, Time.GetUtcNow()).Value();
        db.Users.Add(customer);
        db.Holds.Add(hold);
        await db.SaveChangesAsync(Ct);
        return hold.Id;
    }

    /// <summary>Starts checkout of the only hold through the domain, as the checkout use case will.</summary>
    private async Task BeginCheckoutAsync(DateTimeOffset at)
    {
        await using var db = CreateDbContext();
        var hold = await db.Holds.SingleAsync(Ct);
        var seats = await db.Seats.Where(s => s.HoldId == hold.Id).ToListAsync(Ct);
        hold.BeginCheckout(seats, Policy, at).Value();
        await db.SaveChangesAsync(Ct);
    }
}
