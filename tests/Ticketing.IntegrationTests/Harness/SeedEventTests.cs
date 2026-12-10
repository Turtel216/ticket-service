using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Events;

namespace Ticketing.IntegrationTests.Harness;

public sealed class SeedEventTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task A_seeded_event_is_on_sale_with_every_seat_available_even_After_the_clocked_moved()
    {
        Time.Advance(TimeSpan.FromDays(60));

        var seeded = await SeedEventAsync(seatCount: 4);

        var @event = await (await CreateClient().GetEventAsync(seeded.Event.Id)).JsonAsync();
        @event.GetProperty("status").GetString().ShouldBe("OnSale");
        @event.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Time.GetUtcNow().AddDays(30));
        var seats = await (await CreateClient().GetSeatMapAsync(seeded.Event.Id)).JsonAsync();
        seats.GetProperty("seats").EnumerateArray()
            .Select(static seat => (seat.GetProperty("label").GetString(), seat.GetProperty("status").GetString()))
            .ShouldBe([("A-1-1", "Available"), ("A-1-2", "Available"), ("A-1-3", "Available"), ("A-1-4", "Available")]);
        seeded.Seats.Select(static seat => seat.Label.ToString()).ShouldBe(["A-1-1", "A-1-2", "A-1-3", "A-1-4"]);
    }
}


