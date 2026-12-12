using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;

namespace Ticketing.Application.Holds.CreateHold;

/// <summary>
/// <c>POST /events/{eventId}/holds</c>: the caller holds 1 to 6 seats of one event, all or none.
/// The seats are read with their versions, checked by the domain and
/// written back only where no one changed them in between, no lock is held while the request thinks.
/// </summary>
public sealed class CreateHoldHandler(IAppDbContext db, ICurrentUser caller, HoldPolicy policy, TimeProvider time)
{
    public async Task<Result<HoldDetails>> Handle(CreateHoldCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return await Hold.SelectSeats(command.SeatIds, policy)
            .BindAsync(seatIds => PlaceAsync(command.EventId, seatIds, now, cancellationToken));
    }

    // seatIds are distinct and in ascending order (Hold.SelectSeats).
    private async Task<Result<HoldDetails>> PlaceAsync(
        Guid eventId, IReadOnlyList<Guid> seatIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var @event = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken);
        if (@event is null)
        {
            return ApplicationErrors.NotFound;
        }

        // Tracked, so EF Core remembers the version (xmin) each seat had when read. Ascending ID order, so
        // every request updates overlapping seats in the same order and two holds cannot deadlock (Must 7).
        var seats = await db.Seats
            .Where(s => s.EventId == eventId && seatIds.Contains(s.Id))
            .OrderBy(static s => s.Id)
            .ToListAsync(cancellationToken);

        // A seat of another event looks the same as one that does not exist.
        return seats.Count != seatIds.Count
            ? ApplicationErrors.NotFound
            : await Hold.Create(caller.Id, @event, seats, policy, now)
                .BindAsync(hold => SaveAsync(hold, seats, now, cancellationToken));
    }

    private async Task<Result<HoldDetails>> SaveAsync(
        Hold hold, IReadOnlyList<Seat> seats, DateTimeOffset now, CancellationToken cancellationToken)
    {
        db.Holds.Add(hold);

        // One transaction: the new hold and every seat it claims, or nothing (Must 3).
        await db.SaveChangesAsync(cancellationToken);
        return HoldDetails.From(hold, seats, now);
    }
}
