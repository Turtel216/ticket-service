using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;

namespace Ticketing.Application.Holds.GetHold;

/// <summary>
/// <c>GET /holds/{holdId}</c>: one hold as its owner sees it. The status is the effective
/// one, so a lapsed hold reads as Expired before the sweeper marks it so. Another user's hold is not found.
/// </summary>
public sealed class GetHoldHandler(IAppDbContext db, ICurrentUser caller, TimeProvider time)
{
    public async Task<Result<HoldDetails>> Handle(GetHoldQuery query, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var hold = await db.Holds.AsNoTracking()
            .SingleOrDefaultAsync(h => h.Id == query.HoldId && h.UserId == caller.Id, cancellationToken);
        if (hold is null)
        {
            return ApplicationErrors.NotFound;
        }

        // The seats only give their labels; the prices come from the hold's own snapshot.
        List<Guid> seatIds = [.. hold.Items.Select(static item => item.SeatId)];
        var seats = await db.Seats.AsNoTracking()
            .Where(s => seatIds.Contains(s.Id))
            .ToListAsync(cancellationToken);

        return HoldDetails.From(hold, seats, now);
    }
}
