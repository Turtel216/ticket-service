using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests.Events;

/// <summary>
/// Puts saved seats into each state through the domain, as the hold and checkout use cases will.
/// Every hold belongs to a new customer, so the one-open-hold-per-event rule never gets in the way.
/// </summary>
internal static class SeatStates
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Holds the seats from <paramref name="at"/> until the hold expires, ten minutes later.</summary>
    public static async Task HoldAsync(this PostgresFixture postgres, Guid eventId, IEnumerable<Guid> seatIds, DateTimeOffset at)
    {
        await using var db = postgres.CreateDbContext();
        await PlaceHoldAsync(db, eventId, seatIds, at);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Sells the seats through a hold and a successful checkout, all at <paramref name="at"/>.</summary>
    public static async Task SellAsync(this PostgresFixture postgres, Guid eventId, IEnumerable<Guid> seatIds, DateTimeOffset at)
    {
        await using var db = postgres.CreateDbContext();
        var (hold, seats) = await PlaceHoldAsync(db, eventId, seatIds, at);
        hold.BeginCheckout(seats, Seeded.Policy, at).Value();
        var booking = Booking.Create(hold, at);
        booking.Confirm(booking.StartPayment(at), "pi_test", at);
        hold.Confirm(seats, booking.Id).Value();
        db.Bookings.Add(booking);
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<(Hold Hold, List<Seat> Seats)> PlaceHoldAsync(
        AppDbContext db, Guid eventId, IEnumerable<Guid> seatIds, DateTimeOffset at)
    {
        var ids = seatIds.ToList();
        var @event = await db.Events.SingleAsync(e => e.Id == eventId, Ct);
        var seats = await db.Seats.Where(s => ids.Contains(s.Id)).OrderBy(static s => s.Id).ToListAsync(Ct);
        var customer = Seeded.NewCustomer();
        var hold = Hold.Create(customer.Id, @event, seats, Seeded.Policy, at).Value();
        db.Users.Add(customer);
        db.Holds.Add(hold);
        return (hold, seats);
    }
}
