using System.Net;
using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Holds;

/// <summary>
/// <c>DELETE /holds/{holdId}</c>: the owner releases an Active hold early and its seats are free at once.
/// Releasing it again is harmless.
/// </summary>
public sealed class ReleaseHoldTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task The_owner_releases_a_hold_and_its_seats_are_available_at_once()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id, seeded.Seats[1].Id);
        Time.Advance(TimeSpan.FromMinutes(1));

        var response = await client.ReleaseHoldAsync(holdId);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Released);
        (await db.Seats.OrderBy(static s => s.Id).Select(static s => new { s.Status, s.HoldId, s.HeldUntil }).ToListAsync(Ct))
            .ShouldAllBe(static s => s.Status == SeatStatus.Available && s.HoldId == null && s.HeldUntil == null);
    }

    [Fact]
    public async Task Another_customer_can_hold_the_released_seats_straight_away()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        (await client.ReleaseHoldAsync(holdId)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var response = await CreateClient(await CreateUserAsync()).CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task The_owner_can_hold_again_after_releasing()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        (await client.ReleaseHoldAsync(holdId)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var response = await client.CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_released_hold_reads_as_released()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        await client.ReleaseHoldAsync(holdId);
        Time.SetUtcNow(Now + Policy.Duration);

        var response = await client.GetHoldAsync(holdId);

        (await response.JsonAsync()).GetProperty("status").GetString().ShouldBe("Released", "released stays released past its expiry");
    }

    [Fact]
    public async Task Releasing_twice_answers_204_again_and_leaves_the_seats_alone()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        await client.ReleaseHoldAsync(holdId);
        var nextHold = await CreateClient(await CreateUserAsync()).HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);

        var response = await client.ReleaseHoldAsync(holdId);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(Ct)).HoldId.ShouldBe(nextHold, "the seat now belongs to someone else's hold");
    }

    [Fact]
    public async Task A_lapsed_hold_answers_409_hold_not_active()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        Time.SetUtcNow(Now + Policy.Duration);

        var response = await client.ReleaseHoldAsync(holdId);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "hold_not_active");
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Active, "expiry is the sweeper's write, not the release's");
    }

    [Fact]
    public async Task A_hold_in_checkout_answers_409_hold_not_active()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        await BeginCheckoutAsync(holdId, Ct);

        var response = await client.ReleaseHoldAsync(holdId);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "hold_not_active");
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(Ct)).HoldId.ShouldBe(holdId);
    }

    [Fact]
    public async Task A_release_that_loses_to_a_parallel_release_still_answers_204()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var customer = await CreateUserAsync();
        var holdId = await CreateClient(customer).HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id, seeded.Seats[1].Id);
        var client = ClientInterruptedBy(customer, ct => ReleaseAsync(holdId, ct));

        var response = await client.ReleaseHoldAsync(holdId);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Released);
        (await db.Seats.ToListAsync(Ct)).ShouldAllBe(static s => s.Status == SeatStatus.Available);
    }

    [Fact]
    public async Task A_release_that_loses_to_checkout_answers_409_and_the_seats_stay_held()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var customer = await CreateUserAsync();
        var holdId = await CreateClient(customer).HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id, seeded.Seats[1].Id);
        var client = ClientInterruptedBy(customer, ct => BeginCheckoutAsync(holdId, ct));

        var response = await client.ReleaseHoldAsync(holdId);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "hold_not_active");
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Confirming);
        (await db.Seats.ToListAsync(Ct)).ShouldAllBe(s => s.Status == SeatStatus.Held && s.HoldId == holdId);
    }

    [Fact]
    public async Task Another_customers_hold_answers_404_not_found_and_stays_held()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var holdId = await CreateClient(await CreateUserAsync()).HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);

        var response = await CreateClient(await CreateUserAsync()).ReleaseHoldAsync(holdId);

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Active);
    }

    [Fact]
    public async Task An_unknown_hold_answers_404_not_found()
    {
        var response = await CreateClient(await CreateUserAsync()).ReleaseHoldAsync(Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task An_admin_gets_403_forbidden()
    {
        var response = await CreateClient(await CreateUserAsync(UserRole.Admin)).ReleaseHoldAsync(Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401_unauthenticated()
    {
        var response = await CreateClient().ReleaseHoldAsync(Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe(code);
    }

    /// <summary>Releases the hold through the domain on the test's clock, as another request of the owner's would.</summary>
    private async Task ReleaseAsync(Guid holdId, CancellationToken cancellationToken)
    {
        await using var db = CreateDbContext();
        var (hold, seats) = await LoadAsync(db, holdId, cancellationToken);
        hold.Release(seats, Time.GetUtcNow()).Value();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Starts checkout of the hold through the domain on the test's clock, as the checkout use case will.</summary>
    private async Task BeginCheckoutAsync(Guid holdId, CancellationToken cancellationToken)
    {
        await using var db = CreateDbContext();
        var (hold, seats) = await LoadAsync(db, holdId, cancellationToken);
        hold.BeginCheckout(seats, Policy, Time.GetUtcNow()).Value();
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<(Hold Hold, List<Seat> Seats)> LoadAsync(AppDbContext db, Guid holdId, CancellationToken cancellationToken)
    {
        var hold = await db.Holds.SingleAsync(h => h.Id == holdId, cancellationToken);
        var seatIds = hold.Items.Select(static item => item.SeatId).ToList();
        return (hold, await db.Seats.Where(s => seatIds.Contains(s.Id)).OrderBy(static s => s.Id).ToListAsync(cancellationToken));
    }
}
