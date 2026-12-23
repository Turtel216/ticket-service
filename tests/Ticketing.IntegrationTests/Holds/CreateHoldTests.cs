using System.Net;
using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Events;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Holds;

/// <summary><c>POST /events/{eventId}/holds</c>: a Customer holds 1 to 6 seats of one event, all or none.</summary>
public sealed class CreateHoldTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task A_customer_holds_available_seats_until_the_hold_expires()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        var customer = await CreateUserAsync();
        var (first, second) = (seeded.Seats[0], seeded.Seats[1]);

        var response = await CreateClient(customer).CreateHoldAsync(seeded.Event.Id, second.Id, first.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.JsonAsync();
        var holdId = body.GetProperty("holdId").GetGuid();
        body.ShouldSatisfyAllConditions(
            () => body.GetProperty("status").GetString().ShouldBe("Active"),
            () => body.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(Now.AddMinutes(10)),
            () => body.GetProperty("total").GetProperty("amount").GetInt64().ShouldBe(9000),
            () => body.GetProperty("total").GetProperty("currency").GetString().ShouldBe("EUR"),
            () => body.GetProperty("seats").EnumerateArray()
                .Select(static s => (Id: s.GetProperty("seatId").GetGuid(), Label: s.GetProperty("label").GetString(),
                    Amount: s.GetProperty("price").GetProperty("amount").GetInt64()))
                .ShouldBe(new (Guid Id, string? Label, long Amount)[] { (first.Id, "A-1-1", 4500), (second.Id, "A-1-2", 4500) }
                    .OrderBy(static s => s.Id)));

        await using var db = CreateDbContext();
        var hold = await db.Holds.SingleAsync(Ct);
        (hold.Id, hold.UserId, hold.EventId, hold.Status).ShouldBe((holdId, customer.Id, seeded.Event.Id, HoldStatus.Active));
        (await SeatsAsync(db, seeded)).ShouldBe([
            (SeatStatus.Held, holdId, Now.AddMinutes(10)),
            (SeatStatus.Held, holdId, Now.AddMinutes(10)),
            (SeatStatus.Available, null, null)]);
    }

    [Fact]
    public async Task Seats_held_or_sold_by_others_answer_409_listing_exactly_those_and_nothing_is_held()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        var (free, held, sold) = (seeded.Seats[0], seeded.Seats[1], seeded.Seats[2]);
        await Postgres.HoldAsync(seeded.Event.Id, [held.Id], at: Now);
        await Postgres.SellAsync(seeded.Event.Id, [sold.Id], at: Now);

        var response = await CreateClient(await CreateUserAsync()).CreateHoldAsync(seeded.Event.Id, free.Id, held.Id, sold.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await response.JsonAsync();
        problem.GetProperty("code").GetString().ShouldBe("seats_unavailable");
        problem.GetProperty("unavailableSeatIds").EnumerateArray().Select(static id => id.GetGuid())
            .ShouldBe([.. new[] { held.Id, sold.Id }.Order()]);
        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(s => s.Id == free.Id, Ct)).Status.ShouldBe(SeatStatus.Available);
        (await db.Holds.CountAsync(Ct)).ShouldBe(2, "only the two holds placed before the request");
    }

    [Fact]
    public async Task Expired_seat_is_bookable_without_sweeper()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var seat = seeded.Seats[0].Id;
        var users = await CreateUsersAsync(2);
        var (first, second) = (CreateClient(users[0]), CreateClient(users[1]));
        var lapsed = await first.HoldSeatsAsync(seeded.Event.Id, seat);
        Time.Advance(Policy.Duration + TimeSpan.FromSeconds(1));

        var response = await second.CreateHoldAsync(seeded.Event.Id, seat);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var holdId = (await response.JsonAsync()).GetProperty("holdId").GetGuid();
        var firstNow = await first.GetHoldAsync(lapsed);

        (await firstNow.JsonAsync()).GetProperty("status").GetString().ShouldBe("Expired", "the first user has lost the seat");
        await ShouldBeProblemAsync(await first.ReleaseHoldAsync(lapsed), HttpStatusCode.Conflict, "hold_not_active");

        await using var db = CreateDbContext();
        (await db.Seats.SingleAsync(Ct)).HoldId.ShouldBe(holdId);

        var firstHold = await db.Holds.SingleAsync(h => h.Id == lapsed, Ct);
        firstHold.Status.ShouldBe(HoldStatus.Active, "no sweep has marked it Expired");

        // Checkout has no endpoint yet.
        firstHold.BeginCheckout([], Policy, Time.GetUtcNow())
            .Match(static _ => "checkout started", static error => error.Code)
            .ShouldBe("hold_not_active");

    }

    [Fact]
    public async Task An_event_that_has_started_answers_409_event_not_on_sale()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        Time.SetUtcNow(seeded.Event.StartsAt);

        var response = await CreateClient(await CreateUserAsync()).CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict, "event_not_on_sale");
    }

    [Fact]
    public async Task An_unknown_event_answers_404_not_found()
    {
        var seeded = await SeedEventAsync(seatCount: 1);

        var response = await CreateClient(await CreateUserAsync()).CreateHoldAsync(Guid.CreateVersion7(), seeded.Seats[0].Id);

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task An_unknown_seat_answers_404_not_found()
    {
        var seeded = await SeedEventAsync(seatCount: 1);

        var response = await CreateClient(await CreateUserAsync())
            .CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id, Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_seat_of_another_event_answers_404_not_found()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var other = await SeedEventAsync(seatCount: 1);

        var response = await CreateClient(await CreateUserAsync())
            .CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id, other.Seats[0].Id);

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    public static TheoryData<string, string> InvalidBodies => new()
    {
        { "no seats", """{ "seatIds": [] }""" },
        { "more than six seats", $$"""{ "seatIds": [{{string.Join(", ", Enumerable.Range(0, 7).Select(static _ => $"\"{Guid.CreateVersion7()}\""))}}] }""" },
        { "a seat twice", """{ "seatIds": ["0193a5c2-0000-7000-8000-000000000001", "0193a5c2-0000-7000-8000-000000000001"] }""" },
        { "missing seatIds", "{}" },
        { "null seatIds", """{ "seatIds": null }""" },
        { "a seat ID that is not a UUID", """{ "seatIds": ["A-1-1"] }""" },
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task An_invalid_request_answers_400_validation_failed_and_holds_nothing(string because, string json)
    {
        var seeded = await SeedEventAsync(seatCount: 1);

        var response = await CreateClient(await CreateUserAsync()).CreateHoldAsync(seeded.Event.Id, json);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, because);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("validation_failed", because);
        await using var db = CreateDbContext();
        (await db.Holds.AnyAsync(Ct)).ShouldBeFalse(because);
    }

    [Fact]
    public async Task An_admin_gets_403_forbidden()
    {
        var seeded = await SeedEventAsync(seatCount: 1);

        var response = await CreateClient(await CreateUserAsync(UserRole.Admin)).CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401_unauthenticated()
    {
        var seeded = await SeedEventAsync(seatCount: 1);

        var response = await CreateClient().CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);

        await ShouldBeProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe(code);
    }

    /// <summary>Each seat of the event, in label order: status, holding hold and how long it is held.</summary>
    private static async Task<List<(SeatStatus Status, Guid? HoldId, DateTimeOffset? HeldUntil)>> SeatsAsync(
        AppDbContext db, Seeded seeded) =>
        [.. (await db.Seats.Where(s => s.EventId == seeded.Event.Id).ToListAsync(Ct))
            .OrderBy(static s => s.Label.Number)
            .Select(static s => (s.Status, s.HoldId, s.HeldUntil))];
}
