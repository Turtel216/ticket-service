using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Infrastructure.Configuration;
using Ticketing.Infrastructure.Persistence;

namespace Ticketing.Infrastructure.Background;

/// <summary>
/// Tidies up after lapsed holds, their seats become available and the holds Expired.
/// Nothing depends on it running, because a lapsed seat already counts as free.
/// </summary>
/// <remarks>
/// Both statements first lock the rows they will change and skip any row someone else has locked. So a sweep
/// never frees a seat that a customer is taking over right now, and it never waits, which rules out deadlocks
/// with hold requests and with sweeps of other API instances. Skipped rows are left for the next sweep.
/// </remarks>
internal sealed class HoldExpirySweeper(AppDbContext db, TimeProvider time, IOptions<ExpiryOptions> options)
{
    public async Task<SweepResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var result = new SweepResult(
            SeatsReleased: await ReleaseSeatsAsync(now, cancellationToken),
            HoldsExpired: await ExpireHoldsAsync(now, cancellationToken));

        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private Task<int> ReleaseSeatsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Seats
            .FromSql($"""
                SELECT * FROM seats
                WHERE status = {nameof(SeatStatus.Held)} AND held_until <= {now}
                ORDER BY id LIMIT {options.Value.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ExecuteUpdateAsync(
                static seat => seat
                    .SetProperty(static s => s.Status, SeatStatus.Available)
                    .SetProperty(static s => s.HoldId, (Guid?)null)
                    .SetProperty(static s => s.HeldUntil, (DateTimeOffset?)null),
                cancellationToken);

    // Only Active holds: one in checkout keeps its seats until the payment deadline.
    private Task<int> ExpireHoldsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Holds
            .FromSql($"""
                SELECT * FROM holds
                WHERE status = {nameof(HoldStatus.Active)} AND expires_at <= {now}
                ORDER BY id LIMIT {options.Value.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ExecuteUpdateAsync(
                static hold => hold.SetProperty(static h => h.Status, HoldStatus.Expired),
                cancellationToken);
}
