using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Events;

/// <summary><c>GET /events/{eventId}/seats</c> shows every seat as the availability rule reads it.</summary>
public sealed class SeatMapTests : IAsyncDisposable
{
    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ApiFactory _api;

    public SeatMapTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _api = new ApiFactory(postgres.ConnectionString, _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Client => _api.CreateClient();

    [Fact]
    public async Task Anyone_sees_each_seat_with_its_label_price_and_status()
    {
        var seeded = await SaveAsync(_postgres, seatCount: 1);
        var seat = seeded.Seats[0];

        var response = await Client.GetSeatMapAsync(seeded.Event.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.JsonAsync();
        body.GetProperty("eventId").GetGuid().ShouldBe(seeded.Event.Id);
        var only = body.GetProperty("seats").EnumerateArray().ShouldHaveSingleItem();
        only.ShouldSatisfyAllConditions(
            () => only.GetProperty("seatId").GetGuid().ShouldBe(seat.Id),
            () => only.GetProperty("label").GetString().ShouldBe("A-1-1"),
            () => only.GetProperty("section").GetString().ShouldBe("A"),
            () => only.GetProperty("row").GetString().ShouldBe("1"),
            () => only.GetProperty("number").GetInt32().ShouldBe(1),
            () => only.GetProperty("price").GetProperty("amount").GetInt64().ShouldBe(4500),
            () => only.GetProperty("price").GetProperty("currency").GetString().ShouldBe("EUR"),
            () => only.GetProperty("status").GetString().ShouldBe("Available"));
    }

    [Fact]
    public async Task Seats_come_in_section_row_and_number_order()
    {
        var eventId = await SaveEventAsync(("B", "1", 1), ("A", "2", 1), ("A", "1", 2), ("A", "1", 1));

        var labels = (await SeatsAsync(eventId)).Select(static s => s.GetProperty("label").GetString());

        labels.ShouldBe(["A-1-1", "A-1-2", "A-2-1", "B-1-1"]);
    }

    [Fact]
    public async Task Held_seats_free_up_when_their_hold_lapses_even_without_the_sweeper()
    {
        var seeded = await SaveAsync(_postgres, seatCount: 4);
        var (held, lapsed, sold) = (seeded.Seats[1], seeded.Seats[2], seeded.Seats[3]);
        await _postgres.HoldAsync(seeded.Event.Id, [lapsed.Id], at: Now);                  // held until Now + 10 min
        await _postgres.HoldAsync(seeded.Event.Id, [held.Id], at: Now.AddMinutes(5));      // held until Now + 15 min
        await _postgres.SellAsync(seeded.Event.Id, [sold.Id], at: Now);

        _time.SetUtcNow(Now.AddMinutes(12));
        var statuses = (await SeatsAsync(seeded.Event.Id)).Select(static s => s.GetProperty("status").GetString());

        // Seats A-1-1 to A-1-4: free, held, lapsed, sold.
        statuses.ShouldBe(["Available", "Held", "Available", "Sold"]);
    }

    [Fact]
    public async Task An_unknown_event_answers_404_not_found()
    {
        var response = await Client.GetSeatMapAsync(Guid.CreateVersion7());

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("not_found");
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private async Task<List<JsonElement>> SeatsAsync(Guid eventId)
    {
        var response = await Client.GetSeatMapAsync(eventId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. (await response.JsonAsync()).GetProperty("seats").EnumerateArray()];
    }

    /// <summary>An on-sale event whose seats are saved in the given order, all at 45.00 EUR.</summary>
    private async Task<Guid> SaveEventAsync(params (string Section, string Row, int Number)[] labels)
    {
        var @event = Event.Create("Concert", "Arena", Now.AddDays(30), Now).Value();
        @event.Publish(Now).Value();
        var price = Money.Create(4500, "EUR").Value();
        var seats = @event.CreateSeats(
            [.. labels.Select(l => new SeatSpec(SeatLabel.Create(l.Section, l.Row, l.Number).Value(), price))], Now).Value();

        await using var db = _postgres.CreateDbContext();
        db.Events.Add(@event);
        foreach (var seat in seats)
        {
            // One save per seat, so the rows are stored in the given order rather than sorted by ID.
            db.Seats.Add(seat);
            await db.SaveChangesAsync(Ct);
        }

        return @event.Id;
    }
}
