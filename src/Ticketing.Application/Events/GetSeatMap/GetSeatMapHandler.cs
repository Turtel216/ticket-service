using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;

namespace Ticketing.Application.Events.GetSeatMap;

/// <summary>
/// <c>GET /events/{eventId}/seats</c>: the seat map, open to anyone. Each seat's
/// status follows the availability rule, so seats free up on time even while the sweeper is down.
/// </summary>
public sealed class GetSeatMapHandler(IAppDbContext db, TimeProvider time)
{
    public async Task<Result<SeatMap>> Handle(GetSeatMapQuery query, CancellationToken cancellationToken)
    {
        if (!await db.Events.AnyAsync(e => e.Id == query.EventId, cancellationToken))
        {
            return ApplicationErrors.NotFound;
        }

        var now = time.GetUtcNow();
        var seats = await db.Seats.AsNoTracking()
            .Where(s => s.EventId == query.EventId)
            .OrderBy(static s => s.Label.Section)
            .ThenBy(static s => s.Label.Row)
            .ThenBy(static s => s.Label.Number)
            .ToListAsync(cancellationToken);

        return new SeatMap(query.EventId, [.. seats.Select(seat => SeatMapSeat.From(seat, now))]);
    }
}
