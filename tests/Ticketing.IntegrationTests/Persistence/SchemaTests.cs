using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Persistence;

/// <summary>
/// The database enforces every invariant it can, so a bug in C# fails
/// loudly instead of corrupting data. Each case writes a row the domain would never write.
/// </summary>
public sealed class SchemaTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migrations_cover_the_whole_model()
    {
        await using var db = postgres.CreateDbContext();

        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    // {0} a free seat, {1} a seat held by the Active hold {2}, {3} the event, {4} the customer,
    // {5} a pending booking and {6} its pending payment.
    [Theory]
    [InlineData("UPDATE events SET status = 'Live' WHERE id = {3}", "ck_events_status")]
    [InlineData("UPDATE events SET starts_at = created_at WHERE id = {3}", "ck_events_starts_after_creation")]
    [InlineData("UPDATE users SET role = 'Root' WHERE id = {4}", "ck_users_role")]
    [InlineData("UPDATE seats SET status = 'Reserved' WHERE id = {0}", "ck_seats_status")]
    [InlineData("UPDATE seats SET number = 0 WHERE id = {0}", "ck_seats_number_positive")]
    [InlineData("UPDATE seats SET price_minor = -1 WHERE id = {0}", "ck_seats_price_minor_not_negative")]
    [InlineData("UPDATE seats SET currency = 'eur' WHERE id = {0}", "ck_seats_currency_iso")]
    [InlineData("UPDATE seats SET status = 'Held' WHERE id = {0}", "ck_seats_held")]
    [InlineData("UPDATE seats SET held_until = NULL WHERE id = {1}", "ck_seats_held")]
    [InlineData("UPDATE seats SET status = 'Available' WHERE id = {1}", "ck_seats_held")]
    [InlineData("UPDATE seats SET status = 'Sold' WHERE id = {0}", "ck_seats_sold")]
    [InlineData("UPDATE seats SET booking_id = {5} WHERE id = {1}", "ck_seats_sold")]
    [InlineData("UPDATE holds SET status = 'Paid' WHERE id = {2}", "ck_holds_status")]
    [InlineData("UPDATE holds SET expires_at = created_at WHERE id = {2}", "ck_holds_expires_after_creation")]
    [InlineData("UPDATE holds SET status = 'Confirming' WHERE id = {2}", "ck_holds_payment_deadline")]
    [InlineData("UPDATE holds SET payment_deadline = expires_at WHERE id = {2}", "ck_holds_payment_deadline")]
    [InlineData("UPDATE holds SET status = 'Confirming', payment_deadline = created_at WHERE id = {2}", "ck_holds_payment_deadline_after_expiry")]
    [InlineData("UPDATE hold_items SET price_minor = -1 WHERE seat_id = {1}", "ck_hold_items_price_minor_not_negative")]
    [InlineData("UPDATE bookings SET status = 'Paid' WHERE id = {5}", "ck_bookings_status")]
    [InlineData("UPDATE bookings SET confirmed_at = created_at WHERE id = {5}", "ck_bookings_confirmed_at")]
    [InlineData("UPDATE bookings SET status = 'Confirmed' WHERE id = {5}", "ck_bookings_confirmed_at")]
    [InlineData("UPDATE bookings SET currency = 'EU' WHERE id = {5}", "ck_bookings_currency_iso")]
    [InlineData("UPDATE payments SET status = 'Lost' WHERE id = {6}", "ck_payments_status")]
    [InlineData("UPDATE payments SET amount_minor = -1 WHERE id = {6}", "ck_payments_amount_minor_not_negative")]
    [InlineData("UPDATE payments SET status = 'Succeeded' WHERE id = {6}", "ck_payments_provider_payment_id")]
    [InlineData("UPDATE payments SET provider_payment_id = 'ch_1' WHERE id = {6}", "ck_payments_provider_payment_id")]
    [InlineData("UPDATE payments SET status = 'Declined' WHERE id = {6}", "ck_payments_failure_code")]
    [InlineData("UPDATE payments SET failure_code = 'card_declined' WHERE id = {6}", "ck_payments_failure_code")]
    public async Task Check_constraint_rejects_a_row_the_domain_would_never_write(string sql, string constraint)
    {
        var rows = await SaveOneOfEachAsync();
        await using var db = postgres.CreateDbContext();

        var violation = await ViolationOf(db.Database.ExecuteSqlRawAsync(sql, rows, Ct));

        violation.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
        violation.ConstraintName.ShouldBe(constraint);
    }

    [Fact]
    public async Task Seat_label_is_unique_within_an_event_only()
    {
        var first = await SaveAsync(postgres, seatCount: 1);
        var second = await SaveAsync(postgres, seatCount: 0);
        var label = first.Seats[0].Label;
        var price = first.Seats[0].Price;

        await using (var db = postgres.CreateDbContext())
        {
            db.Seats.Add(Seat.Create(second.Event.Id, label, price, Now));
            await db.SaveChangesAsync(Ct);
        }

        await using var duplicate = postgres.CreateDbContext();
        duplicate.Seats.Add(Seat.Create(first.Event.Id, label, price, Now));

        await ShouldViolateUniqueAsync(duplicate.SaveChangesAsync(Ct), "ux_seats_event_label");
    }

    [Fact]
    public async Task Email_is_unique()
    {
        var existing = NewCustomer();
        await using (var db = postgres.CreateDbContext())
        {
            db.Users.Add(existing);
            await db.SaveChangesAsync(Ct);
        }

        await using var duplicate = postgres.CreateDbContext();
        duplicate.Users.Add(User.Register(existing.Email, "other-hash", UserRole.Customer, Now));

        await ShouldViolateUniqueAsync(duplicate.SaveChangesAsync(Ct), "ux_users_email");
    }

    [Fact]
    public async Task User_has_one_open_hold_per_event_but_may_hold_again_after_releasing()
    {
        var seeded = await SaveAsync(postgres);
        var first = await PlaceHoldAsync(seeded, seatIndex: 0);

        await ShouldViolateUniqueAsync(PlaceHoldAsync(seeded, seatIndex: 1), "ux_holds_user_event_open");

        await using (var db = postgres.CreateDbContext())
        {
            var hold = await db.Holds.SingleAsync(h => h.Id == first.Id, Ct);
            var seats = await db.Seats.Where(s => s.HoldId == first.Id).ToListAsync(Ct);
            hold.Release(seats, Now.AddMinutes(1)).Value();
            await db.SaveChangesAsync(Ct);
        }

        await PlaceHoldAsync(seeded, seatIndex: 1);
    }

    [Fact]
    public async Task Hold_has_one_booking()
    {
        var booking = await StartCheckoutAsync(await SaveAsync(postgres));

        await using var db = postgres.CreateDbContext();
        var hold = await db.Holds.SingleAsync(h => h.Id == booking.HoldId, Ct);
        db.Bookings.Add(Booking.Create(hold, Now.AddMinutes(1)));

        await ShouldViolateUniqueAsync(db.SaveChangesAsync(Ct), "ux_bookings_hold_id");
    }

    [Fact]
    public async Task Booking_has_one_open_payment_even_when_two_checkouts_race()
    {
        var booking = await StartCheckoutAsync(await SaveAsync(postgres), withPayment: false);

        // Both read the booking with no open attempt, so the domain lets each start one.
        await using var first = postgres.CreateDbContext();
        await using var second = postgres.CreateDbContext();
        var firstCopy = await first.Bookings.Include(static b => b.Payments).SingleAsync(b => b.Id == booking.Id, Ct);
        var secondCopy = await second.Bookings.Include(static b => b.Payments).SingleAsync(b => b.Id == booking.Id, Ct);
        firstCopy.StartPayment(Now.AddMinutes(1));
        secondCopy.StartPayment(Now.AddMinutes(1));
        await first.SaveChangesAsync(Ct);

        await ShouldViolateUniqueAsync(second.SaveChangesAsync(Ct), "ux_payments_booking_open");
    }

    [Fact]
    public async Task Resolved_payments_do_not_count_as_open()
    {
        var booking = await StartCheckoutAsync(await SaveAsync(postgres));

        await using (var db = postgres.CreateDbContext())
        {
            var loaded = await db.Bookings.Include(static b => b.Payments).SingleAsync(b => b.Id == booking.Id, Ct);
            loaded.RecordDecline(loaded.Payments.Single(), "card_declined", Now.AddMinutes(2));
            loaded.StartPayment(Now.AddMinutes(2));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateDbContext();
        (await read.Payments.CountAsync(p => p.BookingId == booking.Id, Ct)).ShouldBe(2);
    }

    /// <summary>The IDs the check-constraint cases refer to, in the order of their placeholders.</summary>
    private async Task<object[]> SaveOneOfEachAsync()
    {
        var seeded = await SaveAsync(postgres);
        var hold = await PlaceHoldAsync(seeded, seatIndex: 0);
        var booking = await StartCheckoutAsync(seeded, seatIndex: 2);
        return
        [
            seeded.Seats[1].Id, hold.Items[0].SeatId, hold.Id, seeded.Event.Id, seeded.Customer.Id,
            booking.Id, booking.Payments.Single().Id,
        ];
    }

    private async Task<Hold> PlaceHoldAsync(Seeded seeded, int seatIndex, User? user = null)
    {
        await using var db = postgres.CreateDbContext();
        var @event = await db.Events.SingleAsync(e => e.Id == seeded.Event.Id, Ct);
        var seat = await db.Seats.SingleAsync(s => s.Id == seeded.Seats[seatIndex].Id, Ct);
        var hold = Hold.Create((user ?? seeded.Customer).Id, @event, [seat], Policy, Now).Value();
        db.Holds.Add(hold);
        await db.SaveChangesAsync(Ct);
        return hold;
    }

    /// <summary>A Confirming hold of a second customer, with its booking and, by default, a pending payment.</summary>
    private async Task<Booking> StartCheckoutAsync(Seeded seeded, int seatIndex = 0, bool withPayment = true)
    {
        var buyer = NewCustomer();
        await using (var db = postgres.CreateDbContext())
        {
            db.Users.Add(buyer);
            await db.SaveChangesAsync(Ct);
        }

        var hold = await PlaceHoldAsync(seeded, seatIndex, buyer);
        var checkoutAt = Now.AddMinutes(1);

        await using var checkout = postgres.CreateDbContext();
        var loaded = await checkout.Holds.SingleAsync(h => h.Id == hold.Id, Ct);
        var seats = await checkout.Seats.Where(s => s.HoldId == hold.Id).ToListAsync(Ct);
        loaded.BeginCheckout(seats, Policy, checkoutAt).Value();
        var booking = Booking.Create(loaded, checkoutAt);
        if (withPayment)
        {
            booking.StartPayment(checkoutAt);
        }

        checkout.Bookings.Add(booking);
        await checkout.SaveChangesAsync(Ct);
        return booking;
    }

    private static async Task ShouldViolateUniqueAsync(Task write, string index)
    {
        var violation = await ViolationOf(write);

        violation.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        violation.ConstraintName.ShouldBe(index);
    }

    private static async Task<PostgresException> ViolationOf(Task write)
    {
        try
        {
            await write;
        }
        catch (Exception exception) when (AsPostgres(exception) is { } postgres)
        {
            return postgres;
        }

        throw new ShouldAssertException("Expected the database to reject the write, but it succeeded.");
    }

    // Raw SQL throws PostgresException; SaveChanges wraps it in a DbUpdateException.
    private static PostgresException? AsPostgres(Exception exception) => exception switch
    {
        PostgresException postgres => postgres,
        { InnerException: PostgresException postgres } => postgres,
        _ => null,
    };
}
