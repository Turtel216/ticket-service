using System.Net;
using Ticketing.IntegrationTests.Auth;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Events;

/// <summary><c>GET /events/{eventId}</c> counts available seats by the availability rule, in SQL.</summary>
public sealed class GetEventTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task Anyone_sees_the_event_and_its_available_seat_count()
    {
        var seeded = await SeedEventAsync(seatCount: 3);

        var response = await CreateClient().GetEventAsync(seeded.Event.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.JsonAsync();
        body.ShouldSatisfyAllConditions(
            () => body.GetProperty("id").GetGuid().ShouldBe(seeded.Event.Id),
            () => body.GetProperty("name").GetString().ShouldBe("Concert"),
            () => body.GetProperty("venue").GetString().ShouldBe("Arena"),
            () => body.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Now.AddDays(30)),
            () => body.GetProperty("status").GetString().ShouldBe("OnSale"),
            () => body.GetProperty("availableSeats").GetInt32().ShouldBe(3));
    }

    [Fact]
    public async Task Held_and_sold_seats_are_not_counted_but_lapsed_holds_are()
    {
        var seeded = await SeedEventAsync(seatCount: 4);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[1].Id], at: Now);                // lapses at Now + 10 min
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[2].Id], at: Now.AddMinutes(5));  // lapses at Now + 15 min
        await Postgres.SellAsync(seeded.Event.Id, [seeded.Seats[3].Id], at: Now);

        Time.SetUtcNow(Now.AddMinutes(12));
        var body = await (await CreateClient().GetEventAsync(seeded.Event.Id)).JsonAsync();

        body.GetProperty("availableSeats").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task An_unknown_event_answers_404_not_found()
    {
        var response = await CreateClient().GetEventAsync(Guid.CreateVersion7());

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("not_found");
    }
}
