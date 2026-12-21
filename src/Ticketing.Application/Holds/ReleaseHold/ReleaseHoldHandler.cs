using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Holds;

namespace Ticketing.Application.Holds.ReleaseHold;

/// <summary>
/// <c>DELETE /holds/{holdId}</c>: the owner gives an Active hold back before it expires, and its seats are free
/// at once. Releasing a Released hold again changes nothing and still succeeds.
/// Another user's hold is not found.
/// </summary>
public sealed class ReleaseHoldHandler(IAppDbContext db, ICurrentUser caller, TimeProvider time)
{
    public async Task<Result<Unit>> Handle(ReleaseHoldCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var hold = await HoldsOfCaller(command.HoldId).SingleOrDefaultAsync(cancellationToken);
        if (hold is null)
        {
            return ApplicationErrors.NotFound;
        }

        // Tracked and in ascending ID order, like every write to seats (Must 7).
        List<Guid> seatIds = [.. hold.Items.Select(static item => item.SeatId)];
        var seats = await db.Seats
            .Where(s => seatIds.Contains(s.Id))
            .OrderBy(static s => s.Id)
            .ToListAsync(cancellationToken);

        return await hold.Release(seats, now).BindAsync(_ => SaveAsync(hold.Id, now, cancellationToken));
    }

    private async Task<Result<Unit>> SaveAsync(Guid holdId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The hold and its seats in one write (Must 3). Nothing to write when the hold was already Released.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Ok();
        }
        catch (ConcurrencyConflictException)
        {
            // Another request changed the hold since it was read: a parallel release, or checkout began.
            // Read it again, untracked, to tell the caller which.
            var current = await HoldsOfCaller(holdId).AsNoTracking().SingleAsync(cancellationToken);
            if (current.Status == HoldStatus.Released)
            {
                return Result.Ok();
            }

            if (current.StatusAt(now) != HoldStatus.Active)
            {
                return HoldErrors.NotActive(holdId, current.StatusAt(now));
            }

            // Still Active with time left, so only a seat changed. No one else may touch the seats of such a
            // hold, so this is a bug, not a race.
            throw;
        }
    }

    private IQueryable<Hold> HoldsOfCaller(Guid holdId) =>
        db.Holds.Where(h => h.Id == holdId && h.UserId == caller.Id);
}
