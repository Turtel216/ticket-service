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
            .BindAsync(seatIds => PlaceAsync(command.EventId, seatIds, now, mayRunAgain: true, cancellationToken));
    }

    // seatIds are distinct and in ascending order (Hold.SelectSeats).
    private async Task<Result<HoldDetails>> PlaceAsync(
            Guid eventId, IReadOnlyList<Guid> seatIds, DateTimeOffset now, bool mayRunAgain, CancellationToken cancellationToken)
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
        if (seats.Count != seatIds.Count)
        {
            return ApplicationErrors.NotFound;
        }

        // Tracked too: a lapsed hold of the caller's own blocks the unique index on open holds until it is
        // marked Expired, so it expires in the same write as the new hold (DESIGN.md Section 6).
        var openHold = await OpenHoldsOfCaller(eventId).SingleOrDefaultAsync(cancellationToken);

        return await (openHold?.MakeWayForNewHold(now) ?? Result.Ok())
            .Bind(_ => Hold.Create(caller.Id, @event, seats, policy, now))
            .BindAsync(hold => SaveAsync(hold, seats, now, mayRunAgain, cancellationToken));
    }

    private async Task<Result<HoldDetails>> SaveAsync(
            Hold hold, IReadOnlyList<Seat> seats, DateTimeOffset now, bool mayRunAgain, CancellationToken cancellationToken)
    {
        var versionsRead = seats.ToDictionary(static seat => seat.Id, static seat => seat.Version);
        db.Holds.Add(hold);

        // The new hold and every seat it claims, or nothing. Each seat's UPDATE
        // matches only the version read above, so a seat someone changed since rolls the whole write back.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException e) when (e.Constraint == UniqueIndexes.HoldsUserEventOpen)
        {
            // A parallel request of the same caller opened a hold for the event first.
            return HoldErrors.OpenHoldExists(hold.EventId);
        }

        catch (ConcurrencyConflictException)
        {
            // Another request got there first. Retrying cannot win the seat back.
            if (await ConflictErrorAsync(hold.EventId, versionsRead, now, cancellationToken) is { } error)
            {
                return error;
            }

            if (!mayRunAgain)
            {
                throw;
            }

            db.DiscardChanges();
            return await PlaceAsync(
                hold.EventId, [.. seats.Select(static seat => seat.Id)], now, mayRunAgain: false, cancellationToken);
        }
        return HoldDetails.From(hold, seats, now);
    }

    /// <summary>
    /// Why the write was rolled back, read after the fact: a parallel request of the caller's opened a hold for
    /// the event, or other requests took or changed seats. Null when neither explains it: then only the
    /// caller's lapsed hold changed.
    /// </summary>
    private async Task<DomainError?> ConflictErrorAsync(
        Guid eventId, IReadOnlyDictionary<Guid, uint> versionsRead, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Untracked: the context still holds this request's own unsaved changes to these rows.
        var openHold = await OpenHoldsOfCaller(eventId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (openHold?.StatusAt(now) is HoldStatus.Active or HoldStatus.Confirming)
        {
            return HoldErrors.OpenHoldExists(eventId);
        }

        var lost = await LostSeatsAsync(versionsRead, now, cancellationToken);
        return lost is [] ? null : new SeatsUnavailableError(lost);
    }


    /// <summary>
    /// The seats another request now holds or has sold. If none is (the seats changed but are free again, as
    /// when a lapsed hold was swept), the seats that changed, so the client still learns which ones moved.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> LostSeatsAsync(
        IReadOnlyDictionary<Guid, uint> versionsRead, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<Guid> seatIds = [.. versionsRead.Keys];

        // Untracked: the context still holds this request's own unsaved changes to these seats.
        var current = await db.Seats.AsNoTracking()
            .Where(s => seatIds.Contains(s.Id))
            .OrderBy(static s => s.Id)
            .ToListAsync(cancellationToken);

        List<Guid> taken = [.. current.Where(seat => !seat.IsAvailableAt(now)).Select(static seat => seat.Id)];
        return taken is not []
           ? taken
           : [.. current.Where(seat => seat.Version != versionsRead[seat.Id]).Select(static seat => seat.Id)];
    }

    /// <summary>The caller's Active or Confirming hold for the event; the database allows at most one.</summary>
    private IQueryable<Hold> OpenHoldsOfCaller(Guid eventId) =>
        db.Holds.Where(h => h.UserId == caller.Id && h.EventId == eventId).Where(Hold.Open);

}
