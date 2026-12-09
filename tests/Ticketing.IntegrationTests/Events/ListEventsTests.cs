using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Ticketing.Application.Events.ListEvents;
using Ticketing.Domain.Events;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Events;

/// <summary>
/// <c>GET /events</c> lists upcoming OnSale events in start order, keyset-paged. Other tests add events to
/// the same database meanwhile, so these walk every page and check their own events within the whole list.
/// </summary>
public sealed class ListEventsTests : IAsyncDisposable
{
    private readonly PostgresFixture _postgres;
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ApiFactory _api;

    public ListEventsTests(PostgresFixture postgres)
    {
        _postgres = postgres;
        _api = new ApiFactory(postgres.ConnectionString, _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_on_sale_events_that_have_not_started_are_listed()
    {
        var upcoming = await SaveEventAsync(Now.AddDays(1), EventStatus.OnSale);
        var started = await SaveEventAsync(Now.AddHours(1), EventStatus.OnSale);
        var draft = await SaveEventAsync(Now.AddDays(1), EventStatus.Draft);
        var closed = await SaveEventAsync(Now.AddDays(1), EventStatus.Closed);

        _time.SetUtcNow(Now.AddHours(2));
        var listed = (await WalkAsync(limit: ListEventsQuery.MaxLimit)).Select(static e => e.GetProperty("id").GetGuid()).ToHashSet();

        new[] { upcoming, started, draft, closed }.Where(listed.Contains).ShouldBe([upcoming]);
    }

    [Fact]
    public async Task Each_event_shows_its_name_venue_and_start()
    {
        var id = await SaveEventAsync(Now.AddDays(2), EventStatus.OnSale);

        var listed = (await WalkAsync(limit: ListEventsQuery.MaxLimit)).Single(e => e.GetProperty("id").GetGuid() == id);

        listed.ShouldSatisfyAllConditions(
            () => listed.GetProperty("name").GetString().ShouldBe("Concert"),
            () => listed.GetProperty("venue").GetString().ShouldBe("Arena"),
            () => listed.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(Now.AddDays(2)));
    }

    [Fact]
    public async Task Small_pages_list_every_event_once_in_start_order_even_when_starts_tie()
    {
        // Three events at one instant: with two per page, a page boundary always falls among them.
        var tied = Now.AddDays(60);
        Guid[] mine =
        [
            await SaveEventAsync(tied.AddMinutes(-1), EventStatus.OnSale),
            .. await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SaveEventAsync(tied, EventStatus.OnSale))),
            await SaveEventAsync(tied.AddMinutes(1), EventStatus.OnSale),
        ];

        var events = await WalkAsync(limit: 2);

        var ids = events.Select(static e => e.GetProperty("id").GetGuid()).ToList();
        ids.ShouldBeUnique();
        mine.ShouldBeSubsetOf(ids);
        var starts = events.Select(static e => e.GetProperty("startsAt").GetDateTimeOffset()).ToList();
        starts.ShouldBe([.. starts.Order()]);
    }

    [Fact]
    public async Task The_first_page_holds_the_default_number_of_events_when_no_limit_is_given()
    {
        await Task.WhenAll(Enumerable.Range(0, ListEventsQuery.DefaultLimit + 1).Select(_ => SaveEventAsync(Now.AddDays(3), EventStatus.OnSale)));

        var page = await PageAsync(cursor: null, limit: null);

        page.GetProperty("items").GetArrayLength().ShouldBe(ListEventsQuery.DefaultLimit);
        page.GetProperty("nextCursor").GetString().ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=101")]
    [InlineData("limit=-1")]
    [InlineData("limit=ten")]
    [InlineData("cursor=not-a-cursor")]
    [InlineData("cursor=bm90IGEgY3Vyc29y")]                                     // base64url of "not a cursor"
    [InlineData("cursor=OTAwMDAwMDAwMDAwMDAwMDAwMDowMTkzYTVjMmFiY2RlZjAxMjM0NTY3ODlhYmNkZWYwMQ")]  // ticks that fit a long but not a DateTimeOffset
    public async Task A_bad_limit_or_cursor_answers_400_validation_failed(string query)
    {
        var response = await _api.CreateClient().GetAsync(new Uri($"/api/v1/events?{query}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("validation_failed");
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    /// <summary>Every listed event, following nextCursor until the last page.</summary>
    private async Task<List<JsonElement>> WalkAsync(int limit)
    {
        var events = new List<JsonElement>();
        string? cursor = null;
        do
        {
            var page = await PageAsync(cursor, limit);
            events.AddRange(page.GetProperty("items").EnumerateArray());
            cursor = page.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null);

        return events;
    }

    private async Task<JsonElement> PageAsync(string? cursor, int? limit)
    {
        var response = await _api.CreateClient().ListEventsAsync(cursor, limit);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.JsonAsync();
        page.GetProperty("items").GetArrayLength().ShouldBeLessThanOrEqualTo(limit ?? ListEventsQuery.DefaultLimit);
        return page;
    }

    /// <summary>An event without seats, created at <see cref="Seeded.Now"/> and brought into the given status.</summary>
    private async Task<Guid> SaveEventAsync(DateTimeOffset startsAt, EventStatus status)
    {
        var @event = Event.Create("Concert", "Arena", startsAt, Now).Value();
        if (status != EventStatus.Draft)
        {
            @event.Publish(Now).Value();
        }

        if (status == EventStatus.Closed)
        {
            @event.Close();
        }

        await using var db = _postgres.CreateDbContext();
        db.Events.Add(@event);
        await db.SaveChangesAsync(Ct);
        return @event.Id;
    }
}
