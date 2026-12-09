using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Application.Events.ListEvents;

/// <summary>
/// <c>GET /events</c>: upcoming OnSale events, soonest first, open to anyone.
/// Pages are keyset-paged on (start, ID), so an event added meanwhile never shifts a page or repeats an event.
/// </summary>
public sealed class ListEventsHandler(IAppDbContext db, TimeProvider time)
{
    public async Task<Result<EventPage>> Handle(ListEventsQuery query, CancellationToken cancellationToken) =>
        await PageRequest.From(query).Match(
            page => FetchAsync(page, cancellationToken),
            static error => Task.FromResult<Result<EventPage>>(error));

    private async Task<Result<EventPage>> FetchAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var upcoming = db.Events.AsNoTracking().Where(Event.OnSaleAt(time.GetUtcNow()));
        var rest = page.After is { } after
            ? upcoming.Where(e => e.StartsAt > after.StartsAt || (e.StartsAt == after.StartsAt && e.Id.CompareTo(after.Id) > 0))
            : upcoming;

        // One more than asked for tells whether a next page exists.
        var items = await rest
            .OrderBy(static e => e.StartsAt)
            .ThenBy(static e => e.Id)
            .Take(page.Limit + 1)
            .Select(static e => new EventSummary(e.Id, e.Name, e.Venue, e.StartsAt))
            .ToListAsync(cancellationToken);

        return items.Count > page.Limit
            ? new EventPage(items[..page.Limit], EventCursor.After(items[page.Limit - 1]).Encode())
            : new EventPage(items, NextCursor: null);
    }

    private sealed record PageRequest(EventCursor? After, int Limit)
    {
        public static Result<PageRequest> From(ListEventsQuery query) =>
            (query.Limit ?? ListEventsQuery.DefaultLimit) switch
            {
                < 1 or > ListEventsQuery.MaxLimit => DomainError.Validation(
                    $"The limit must be 1 to {ListEventsQuery.MaxLimit}, not {query.Limit}."),
                var limit when query.Cursor is null => new PageRequest(null, limit),
                var limit => EventCursor.Decode(query.Cursor).Map(after => new PageRequest(after, limit)),
            };
    }
}
