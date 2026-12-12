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
        // every request updates overlapping seats in the same order and two holds cannot deadlock.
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
        var versionsRead = seats.ToDictionary(static seat => seat.Id, static seat => seat.Version);
        db.Holds.Add(hold);

        // The new hold and every seat it claims, or nothing. Each seat's UPDATE
        // matches only the version read above, so a seat someone changed since rolls the whole write back.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // Another request got there first. Retrying cannot win the seat back.
            return await LostSeatsAsync(versionsRead, now, cancellationToken);
        }
        return HoldDetails.From(hold, seats, now);
    }

    /// <summary>
    /// The seats another request now holds or has sold. If none is (the seats changed but are free again, as
    /// when a lapsed hold was swept), the seats that changed, so the client still learns which ones moved.
    /// </summary>
    private async Task<SeatsUnavailableError> LostSeatsAsync(
        IReadOnlyDictionary<Guid, uint> versionsRead, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<Guid> seatIds = [.. versionsRead.Keys];

        // Untracked: the context still holds this request's own unsaved changes to these seats.
        var current = await db.Seats.AsNoTracking()
            .Where(s => seatIds.Contains(s.Id))
            .OrderBy(static s => s.Id)
            .ToListAsync(cancellationToken);

        List<Guid> taken = [.. current.Where(seat => !seat.IsAvailableAt(now)).Select(static seat => seat.Id)];
        return new SeatsUnavailableError(taken is not []
            ? taken
            : [.. current.Where(seat => seat.Version != versionsRead[seat.Id]).Select(static seat => seat.Id)]);
    }
}
