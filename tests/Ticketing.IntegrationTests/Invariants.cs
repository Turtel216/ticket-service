using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;

namespace Ticketing.IntegrationTests;

/// <summary>A rule every test must leave intact, as a query returning one line per row that breaks it.</summary>
internal sealed record Invariant(int Number, string Rule, Func<DateTimeOffset, FormattableString> Query);

internal sealed record Violation(Invariant Invariant, string Row)
{
    public override string ToString() => $"{Invariant.Number}. {Invariant.Rule}: {Row}";
}

/// <summary>
/// The invariants numbered as there and checked after every integration test.
/// They read the tables directly rather than through the EF mapping, so a mapping bug cannot hide a
/// violation. Status values are parameters spelled from the C# enums, so a renamed member cannot leave
/// behind a literal that silently matches nothing.
/// </summary>
internal static class Invariants
{
    private const string Held = nameof(SeatStatus.Held);
    private const string Sold = nameof(SeatStatus.Sold);
    private const string Confirmed = nameof(BookingStatus.Confirmed);
    private const string Succeeded = nameof(PaymentStatus.Succeeded);
    private static string[] Open => [nameof(HoldStatus.Active), nameof(HoldStatus.Confirming)];

    /// <summary>
    /// A hold is live while it is open and its seats are still reserved for it: until its expiry, or for a
    /// Confirming hold until its payment deadline, which is never earlier.
    /// </summary>
    public static IReadOnlyList<Invariant> All { get; } =
    [
        new(1, "A Held seat belongs to an open hold, or its HeldUntil has passed", now => $"""
            SELECT format('seat %s is Held until %s by hold %s, which is %s', s.id, s.held_until, h.id, h.status) AS "Value"
            FROM seats s JOIN holds h ON h.id = s.hold_id
            WHERE s.status = {Held} AND s.held_until > {now} AND h.status <> ALL ({Open})
            """),
        new(2, "No seat belongs to two live holds", now => $"""
            SELECT format('seat %s is in live holds %s and %s', a.seat_id, a.hold_id, b.hold_id) AS "Value"
            FROM hold_items a
            JOIN hold_items b ON b.seat_id = a.seat_id AND b.hold_id > a.hold_id
            JOIN holds ha ON ha.id = a.hold_id
            JOIN holds hb ON hb.id = b.hold_id
            WHERE ha.status = ANY ({Open}) AND coalesce(ha.payment_deadline, ha.expires_at) > {now}
              AND hb.status = ANY ({Open}) AND coalesce(hb.payment_deadline, hb.expires_at) > {now}
            """),
        new(3, "A Sold seat belongs to exactly one Confirmed booking, the one it names", _ => $"""
            SELECT format('seat %s is Sold to booking %s, but is in the holds of %s Confirmed bookings, %s of them that one',
                          s.id, s.booking_id, count(b.id), count(b.id) FILTER (WHERE b.id = s.booking_id)) AS "Value"
            FROM seats s
            LEFT JOIN hold_items i ON i.seat_id = s.id
            LEFT JOIN bookings b ON b.hold_id = i.hold_id AND b.status = {Confirmed}
            WHERE s.status = {Sold}
            GROUP BY s.id, s.booking_id
            HAVING count(b.id) <> 1 OR count(b.id) FILTER (WHERE b.id = s.booking_id) <> 1
            """),
        new(4, "A booking has at most one Succeeded payment", _ => $"""
            SELECT format('booking %s has %s Succeeded payments', booking_id, count(*)) AS "Value"
            FROM payments
            WHERE status = {Succeeded}
            GROUP BY booking_id
            HAVING count(*) > 1
            """),
    ];

    /// <summary>Every row that breaks an invariant at <paramref name="now"/>, the clock the test ran on.</summary>
    public static async Task<IReadOnlyList<Violation>> FindViolationsAsync(
        PostgresFixture postgres, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var db = postgres.CreateDbContext();
        List<Violation> violations = [];
        foreach (var invariant in All)
        {
            var rows = await db.Database.SqlQuery<string>(invariant.Query(now)).ToListAsync(cancellationToken);
            violations.AddRange(rows.Select(row => new Violation(invariant, row)));
        }

        return violations;
    }

    public static async Task AssertAsync(PostgresFixture postgres, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await FindViolationsAsync(postgres, now, cancellationToken)).ShouldBeEmpty(
            $"the database breaks the invariants at {now:O}");
}
