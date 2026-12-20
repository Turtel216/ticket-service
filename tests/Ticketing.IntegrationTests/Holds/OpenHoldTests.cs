using System.Net;
using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Holds;

/// <summary>
/// A customer has at most one open hold per event: a second one answers 409
/// <c>open_hold_exists</c>, unless the first has lapsed, in which case it expires to make way.
/// </summary>
public sealed class OpenHoldTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task A_second_hold_for_the_same_event_answers_409_open_hold_exists_and_holds_nothing_more()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var client = CreateClient(await CreateUserAsync());
        (await client.CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id)).StatusCode.ShouldBe(HttpStatusCode.Created);
        Time.Advance(Policy.Duration - TimeSpan.FromSeconds(1));

        var response = await client.CreateHoldAsync(seeded.Event.Id, seeded.Seats[1].Id);

        await ShouldBeOpenHoldExistsAsync(response);
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Active);
        (await db.Seats.SingleAsync(s => s.Id == seeded.Seats[1].Id, Ct)).Status.ShouldBe(SeatStatus.Available);
    }

    [Fact]
    public async Task A_hold_in_checkout_blocks_the_owners_next_hold_even_past_its_expiry()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var customer = await CreateUserAsync();
        var holdId = await HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[0].Id], Ct);
        await BeginCheckoutAsync(holdId, at: Now + Policy.Duration - TimeSpan.FromSeconds(1));
        Time.SetUtcNow(Now + Policy.Duration + TimeSpan.FromSeconds(30));

        var response = await CreateClient(customer).CreateHoldAsync(seeded.Event.Id, seeded.Seats[1].Id);

        await ShouldBeOpenHoldExistsAsync(response);
    }

    [Fact]
    public async Task An_open_hold_for_another_event_does_not_block_a_hold()
    {
        var (first, second) = (await SeedEventAsync(seatCount: 1), await SeedEventAsync(seatCount: 1));
        var client = CreateClient(await CreateUserAsync());
        (await client.CreateHoldAsync(first.Event.Id, first.Seats[0].Id)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var response = await client.CreateHoldAsync(second.Event.Id, second.Seats[0].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_released_hold_does_not_block_the_owners_next_hold()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var customer = await CreateUserAsync();
        var released = await HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[0].Id], Ct);
        await ReleaseAsync(released, at: Now.AddMinutes(1));

        var response = await CreateClient(customer).CreateHoldAsync(seeded.Event.Id, seeded.Seats[1].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Stale_own_hold_expires_when_the_owner_holds_again()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var customer = await CreateUserAsync();
        var stale = await HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[0].Id], Ct);
        Time.SetUtcNow(Now + Policy.Duration);

        var response = await CreateClient(customer).CreateHoldAsync(seeded.Event.Id, seeded.Seats[1].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var holdId = (await response.JsonAsync()).GetProperty("holdId").GetGuid();
        await using var db = CreateDbContext();
        (await db.Holds.OrderBy(static h => h.CreatedAt).ThenBy(static h => h.Id).Select(static h => new { h.Id, h.Status })
                .ToListAsync(Ct))
            .ShouldBe([new { Id = stale, Status = HoldStatus.Expired }, new { Id = holdId, Status = HoldStatus.Active }]);
    }

    [Fact]
    public async Task The_owner_can_hold_the_seats_of_their_lapsed_hold_again()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var customer = await CreateUserAsync();
        await HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[0].Id], Ct);
        Time.SetUtcNow(Now + Policy.Duration);

        var response = await CreateClient(customer).CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var holdId = (await response.JsonAsync()).GetProperty("holdId").GetGuid();
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(Ct)).HoldId.ShouldBe(holdId);
    }

    [Fact]
    public async Task Same_user_parallel_holds_one_event()
    {
        const int Rounds = 10;
        var seeded = await SeedEventAsync(seatCount: 2 * Rounds);
        var customers = await CreateUsersAsync(Rounds);

        foreach (var (customer, round) in customers.Select(static (c, i) => (c, i)))
        {
            var client = CreateClient(customer);
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var requests = new[] { seeded.Seats[2 * round], seeded.Seats[(2 * round) + 1] }
                .Select(async seat =>
                {
                    await start.Task;
                    return await client.CreateHoldAsync(seeded.Event.Id, seat.Id);
                })
                .ToList();
            start.SetResult();

            var responses = await Task.WhenAll(requests);

            responses.Select(static r => r.StatusCode).Order().ToList()
                .ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict], $"round {round}");
            await ShouldBeOpenHoldExistsAsync(responses.Single(static r => r.StatusCode == HttpStatusCode.Conflict));
            await AssertInvariantsAsync();
        }
    }

    [Fact]
    public async Task A_hold_the_owner_opens_while_the_request_thinks_answers_409_open_hold_exists()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var (wanted, rivals) = (seeded.Seats[0], seeded.Seats[1]);
        var customer = await CreateUserAsync();
        Guid rivalHold = default;
        var client = ClientInterruptedBy(customer, async ct =>
            rivalHold = await HoldAsAsync(customer.Id, seeded.Event.Id, [rivals.Id], ct));

        var response = await client.CreateHoldAsync(seeded.Event.Id, wanted.Id);

        await ShouldBeOpenHoldExistsAsync(response);
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Id.ShouldBe(rivalHold, "the unique index rolled the losing hold back");
        (await db.Seats.SingleAsync(s => s.Id == wanted.Id, Ct)).Status.ShouldBe(SeatStatus.Available);
    }

    [Fact]
    public async Task A_seat_the_owners_parallel_request_took_answers_open_hold_exists_rather_than_seats_unavailable()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var seat = seeded.Seats[0];
        var customer = await CreateUserAsync();
        var client = ClientInterruptedBy(customer, ct => HoldAsAsync(customer.Id, seeded.Event.Id, [seat.Id], ct));

        var response = await client.CreateHoldAsync(seeded.Event.Id, seat.Id);

        await ShouldBeOpenHoldExistsAsync(response);
    }

    [Fact]
    public async Task A_lapsed_hold_the_owners_parallel_request_replaced_answers_open_hold_exists()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        var customer = await CreateUserAsync();
        var stale = await HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[0].Id], Ct);
        Time.SetUtcNow(Now + Policy.Duration);
        var client = ClientInterruptedBy(customer, ct => HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[2].Id], ct));

        var response = await client.CreateHoldAsync(seeded.Event.Id, seeded.Seats[1].Id);

        await ShouldBeOpenHoldExistsAsync(response);
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(h => h.Id == stale, Ct)).Status.ShouldBe(HoldStatus.Expired);
        (await db.Seats.SingleAsync(s => s.Id == seeded.Seats[1].Id, Ct)).Status.ShouldBe(SeatStatus.Available);
    }

    [Fact]
    public async Task A_lapsed_hold_swept_while_the_request_thinks_does_not_fail_the_request()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var customer = await CreateUserAsync();
        var stale = await HoldAsAsync(customer.Id, seeded.Event.Id, [seeded.Seats[0].Id], Ct);
        Time.SetUtcNow(Now + Policy.Duration);
        var client = ClientInterruptedBy(customer, ct => SweepAsync(stale, ct));

        var response = await client.CreateHoldAsync(seeded.Event.Id, seeded.Seats[1].Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, "the sweep did what the request was about to do; it runs once more");
        var holdId = (await response.JsonAsync()).GetProperty("holdId").GetGuid();
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(h => h.Id == stale, Ct)).Status.ShouldBe(HoldStatus.Expired);
        (await db.Seats.SingleAsync(s => s.Id == seeded.Seats[1].Id, Ct)).HoldId.ShouldBe(holdId);
    }

    private static async Task ShouldBeOpenHoldExistsAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("open_hold_exists");
    }

    /// <summary>
    /// Holds the seats for <paramref name="userId"/> through the domain on the test's clock, as another request of
    /// theirs would: their lapsed hold for the event, if any, expires to make way.
    /// </summary>
    private async Task<Guid> HoldAsAsync(Guid userId, Guid eventId, IReadOnlyList<Guid> seatIds, CancellationToken cancellationToken)
    {
        var now = Time.GetUtcNow();
        await using var db = CreateDbContext();
        var @event = await db.Events.SingleAsync(e => e.Id == eventId, cancellationToken);
        var seats = await db.Seats.Where(s => seatIds.Contains(s.Id)).OrderBy(static s => s.Id).ToListAsync(cancellationToken);
        var open = await db.Holds.Where(h => h.UserId == userId && h.EventId == eventId).Where(Hold.Open)
            .SingleOrDefaultAsync(cancellationToken);
        open?.MakeWayForNewHold(now).Value();
        var hold = Hold.Create(userId, @event, seats, Policy, now).Value();
        db.Holds.Add(hold);
        await db.SaveChangesAsync(cancellationToken);
        return hold.Id;
    }

    /// <summary>Marks a lapsed hold Expired on the test's clock, as the sweeper does.</summary>
    private async Task SweepAsync(Guid holdId, CancellationToken cancellationToken)
    {
        await using var db = CreateDbContext();
        var hold = await db.Holds.SingleAsync(h => h.Id == holdId, cancellationToken);
        hold.Expire(Time.GetUtcNow()).Value();
        await db.SaveChangesAsync(cancellationToken);
    }


    private async Task BeginCheckoutAsync(Guid holdId, DateTimeOffset at)
    {
        await using var db = CreateDbContext();
        var (hold, seats) = await LoadAsync(db, holdId);
        hold.BeginCheckout(seats, Policy, at).Value();
        await db.SaveChangesAsync(Ct);
    }

    private async Task ReleaseAsync(Guid holdId, DateTimeOffset at)
    {
        await using var db = CreateDbContext();
        var (hold, seats) = await LoadAsync(db, holdId);
        hold.Release(seats, at).Value();
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<(Hold Hold, List<Seat> Seats)> LoadAsync(AppDbContext db, Guid holdId)
    {
        var hold = await db.Holds.SingleAsync(h => h.Id == holdId, Ct);
        var seatIds = hold.Items.Select(static item => item.SeatId).ToList();
        return (hold, await db.Seats.Where(s => seatIds.Contains(s.Id)).OrderBy(static s => s.Id).ToListAsync(Ct));
    }
}
