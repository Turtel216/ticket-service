using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Application.Events.GetEventDetails;

/// <summary>
/// <c>GET /events/{eventId}</c>: one event with its available-seat count, open to anyone.
/// The database counts with the availability rule, so lapsed holds count as available.
/// </summary>
public sealed class GetEventDetailsHandler(IAppDbContext db, TimeProvider time)
{
    public async Task<Result<EventDetails>> Handle(GetEventDetailsQuery query, CancellationToken cancellationToken)
    {
        var isAvailable = Seat.AvailableAt(time.GetUtcNow());
        var details = await db.Events.AsNoTracking()
            .Where(e => e.Id == query.EventId)
            .Select(e => new EventDetails(
                e.Id, e.Name, e.Venue, e.StartsAt, e.Status, db.Seats.Where(s => s.EventId == e.Id).Count(isAvailable)))
            .SingleOrDefaultAsync(cancellationToken);

        return details is null ? ApplicationErrors.NotFound : details;
    }
}
