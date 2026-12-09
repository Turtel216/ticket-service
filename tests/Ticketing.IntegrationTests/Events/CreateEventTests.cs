using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Ticketing.Application.Events.CreateEvent;
using Ticketing.Domain.Users;
using Ticketing.IntegrationTests.Auth;
using static Ticketing.IntegrationTests.Events.EventsApi;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Events;

/// <summary><c>POST /events</c>: an Admin creates an event, on sale at once, with its whole seat layout.</summary>
public sealed class CreateEventTests : IAsyncDisposable
{
    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ApiFactory _api;

    public CreateEventTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _api = new ApiFactory(postgres.ConnectionString, _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string AdminToken => Tokens.For(UserRole.Admin, _time);

    [Fact]
    public async Task An_admin_creates_an_event_that_is_on_sale_with_every_seat_available()
    {
        var body = NewEvent(Now, Section("A", Row("1", 2), Row("2", 1, amount: 3000)), Section("B", Row("1", 1)));

        var response = await _api.CreateClient().CreateEventAsync(body, AdminToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = await response.JsonAsync();
        created.ShouldSatisfyAllConditions(
            () => created.GetProperty("name").GetString().ShouldStartWith("Concert "),
            () => created.GetProperty("venue").GetString().ShouldBe("Arena"),
            () => created.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Now.AddDays(30)),
            () => created.GetProperty("status").GetString().ShouldBe("OnSale"),
            () => created.GetProperty("availableSeats").GetInt32().ShouldBe(4));
        var seats = await (await _api.CreateClient().GetSeatMapAsync(created.GetProperty("id").GetGuid())).JsonAsync();
        seats.GetProperty("seats").EnumerateArray()
            .Select(static s => (
                s.GetProperty("label").GetString(),
                s.GetProperty("price").GetProperty("amount").GetInt64(),
                s.GetProperty("status").GetString()))
            .ShouldBe([("A-1-1", 4500, "Available"), ("A-1-2", 4500, "Available"), ("A-2-1", 3000, "Available"), ("B-1-1", 4500, "Available")]);
    }

    [Fact]
    public async Task The_location_points_at_the_new_event()
    {
        var response = await _api.CreateClient().CreateEventAsync(NewEvent(Now, Section("A", Row("1", 1))), AdminToken);
        var id = (await response.JsonAsync()).GetProperty("id").GetGuid();

        response.Headers.Location.ShouldNotBeNull().AbsolutePath.ShouldBe($"/api/v1/events/{id}");
        var fetched = await _api.CreateClient().GetAsync(response.Headers.Location, Ct);
        (await fetched.JsonAsync()).GetProperty("id").GetGuid().ShouldBe(id);
    }

    [Fact]
    public async Task A_customer_gets_403_forbidden()
    {
        var response = await _api.CreateClient()
            .CreateEventAsync(NewEvent(Now, Section("A", Row("1", 1))), Tokens.For(UserRole.Customer, _time));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("forbidden");
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401_unauthenticated()
    {
        var response = await _api.CreateClient().CreateEventAsync(NewEvent(Now, Section("A", Row("1", 1))), token: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("unauthenticated");
    }

    public static TheoryData<string, string> InvalidRequests => new()
    {
        { "blank name", """{ "name": " " }""" },
        { "blank venue", """{ "venue": "" }""" },
        { "start in the past", """{ "startsAt": "2026-12-04T14:59:59Z" }""" },
        { "start now", """{ "startsAt": "2026-12-04T15:00:00Z" }""" },
        { "no sections", """{ "sections": [] }""" },
        { "section without rows", """{ "sections": [{ "name": "A", "rows": [] }] }""" },
        { "blank section name", """{ "sections": [{ "name": "", "rows": [{ "name": "1", "seatCount": 1, "price": { "amount": 1, "currency": "EUR" } }] }] }""" },
        { "blank row name", """{ "sections": [{ "name": "A", "rows": [{ "name": " ", "seatCount": 1, "price": { "amount": 1, "currency": "EUR" } }] }] }""" },
        { "row without seats", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 0, "price": { "amount": 1, "currency": "EUR" } }] }] }""" },
        { "negative price", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 1, "price": { "amount": -1, "currency": "EUR" } }] }] }""" },
        { "unknown currency shape", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 1, "price": { "amount": 1, "currency": "EURO" } }] }] }""" },
        { "two currencies", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 1, "price": { "amount": 1, "currency": "EUR" } }, { "name": "2", "seatCount": 1, "price": { "amount": 1, "currency": "USD" } }] }] }""" },
        { "a row twice", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 2, "price": { "amount": 1, "currency": "EUR" } }, { "name": "1", "seatCount": 1, "price": { "amount": 1, "currency": "EUR" } }] }] }""" },
        { "too many seats", $$"""{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": {{CreateEventCommand.MaxSeats + 1}}, "price": { "amount": 1, "currency": "EUR" } }] }] }""" },
        { "seat count overflowing int", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 2147483647, "price": { "amount": 1, "currency": "EUR" } }, { "name": "2", "seatCount": 2147483647, "price": { "amount": 1, "currency": "EUR" } }] }] }""" },
        { "missing sections", """{ "sections": null }""" },
        { "missing rows", """{ "sections": [{ "name": "A" }] }""" },
        { "missing price", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 1 }] }] }""" },
        { "missing currency", """{ "sections": [{ "name": "A", "rows": [{ "name": "1", "seatCount": 1, "price": { "amount": 1 } }] }] }""" },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task An_invalid_event_answers_400_validation_failed_and_saves_nothing(string because, string overrides)
    {
        var body = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(NewEvent(Now, Section("A", Row("1", 1)))))!.AsObject();
        foreach (var (key, value) in JsonNode.Parse(overrides)!.AsObject())
        {
            body[key] = value?.DeepClone();
        }

        var response = await _api.CreateClient().CreateEventAsync(body, AdminToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, because);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("validation_failed", because);
        var name = body["name"]!.GetValue<string>();
        await using var db = _postgres.CreateDbContext();
        (await db.Events.CountAsync(e => e.Name == name, Ct)).ShouldBe(0, because);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();
}
