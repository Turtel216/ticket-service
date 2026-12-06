using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Persistence;

/// <summary>Each aggregate survives a save and a load in a fresh context unchanged.</summary>
public sealed class MappingTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Event_and_seats_round_trip_with_label_price_and_status()
    {
        var seeded = await SaveAsync(postgres);

        await using var db = postgres.CreateDbContext();
        var @event = await db.Events.SingleAsync(e => e.Id == seeded.Event.Id, Ct);
        var seats = await db.Seats.Where(s => s.EventId == seeded.Event.Id).OrderBy(static s => s.Id).ToListAsync(Ct);

        @event.ShouldSatisfyAllConditions(
            () => @event.Name.ShouldBe("Concert"),
            () => @event.Venue.ShouldBe("Arena"),
            () => @event.StartsAt.ShouldBe(Now.AddDays(30)),
            () => @event.Status.ShouldBe(EventStatus.OnSale),
            () => @event.CreatedAt.ShouldBe(Now));
        seats.Select(static s => (s.Id, s.Label, s.Price, s.Status))
            .ShouldBe(seeded.Seats.OrderBy(static s => s.Id).Select(static s => (s.Id, s.Label, s.Price, SeatStatus.Available)));
        seats.ShouldAllBe(static s => s.Version != 0);
    }

    [Fact]
    public async Task User_round_trips_with_the_normalized_email()
    {
        var user = User.Register(
            Email.Create($"  Ann-{Guid.NewGuid():N}@Example.COM ").Value(), "hash", UserRole.Admin, Now);
        await using (var db = postgres.CreateDbContext())
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateDbContext();
        var loaded = await read.Users.SingleAsync(u => u.Email == user.Email, Ct);

        loaded.ShouldSatisfyAllConditions(
            () => loaded.Id.ShouldBe(user.Id),
            () => loaded.Email.Value.ShouldBe(user.Email.Value.ToLowerInvariant()),
            () => loaded.PasswordHash.ShouldBe("hash"),
            () => loaded.Role.ShouldBe(UserRole.Admin),
            () => loaded.CreatedAt.ShouldBe(Now));
    }

    [Fact]
    public async Task Hold_round_trips_with_its_items_and_holds_its_seats()
    {
        var seeded = await SaveAsync(postgres);
        var hold = await PlaceHoldAsync(seeded, seeded.Customer, seatCount: 2);

        await using var db = postgres.CreateDbContext();
        var loaded = await db.Holds.SingleAsync(h => h.Id == hold.Id, Ct);
        var seats = await db.Seats.Where(s => s.HoldId == hold.Id).ToListAsync(Ct);

        loaded.ShouldSatisfyAllConditions(
            () => loaded.UserId.ShouldBe(seeded.Customer.Id),
            () => loaded.EventId.ShouldBe(seeded.Event.Id),
            () => loaded.Status.ShouldBe(HoldStatus.Active),
            () => loaded.CreatedAt.ShouldBe(Now),
            () => loaded.ExpiresAt.ShouldBe(Now + Policy.Duration),
            () => loaded.PaymentDeadline.ShouldBeNull(),
            () => loaded.Items.ShouldBe(hold.Items),
            () => loaded.Total.ShouldBe(Money.Create(9000, "EUR").Value()));
        seats.ShouldAllBe(s => s.Status == SeatStatus.Held && s.HeldUntil == hold.ExpiresAt);
    }

    [Fact]
    public async Task Loaded_hold_moves_its_loaded_seats()
    {
        var seeded = await SaveAsync(postgres);
        var hold = await PlaceHoldAsync(seeded, seeded.Customer, seatCount: 3);

        await using (var db = postgres.CreateDbContext())
        {
            var loaded = await db.Holds.SingleAsync(h => h.Id == hold.Id, Ct);
            var seats = await LoadSeatsAsync(db, loaded);
            loaded.Release(seats, Now.AddMinutes(1)).Value();
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateDbContext();
        (await read.Holds.SingleAsync(h => h.Id == hold.Id, Ct)).Status.ShouldBe(HoldStatus.Released);
        (await read.Seats.Where(s => s.EventId == seeded.Event.Id).ToListAsync(Ct))
            .ShouldAllBe(static s => s.Status == SeatStatus.Available && s.HoldId == null && s.HeldUntil == null);
    }

    [Fact]
    public async Task Hold_whose_items_load_out_of_seat_order_still_moves_its_seats()
    {
        var seeded = await SaveAsync(postgres);
        var hold = await PlaceHoldAsync(seeded, seeded.Customer, seatCount: 3);

        // EF Core orders an included collection by its parent only, so without an index scan the
        // items come back in heap order. A no-op update moves the lowest seat's item to the end.
        await using (var db = postgres.CreateDbContext())
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE hold_items SET price_minor = price_minor WHERE seat_id = {hold.Items[0].SeatId}", Ct);
        }

        await using (var db = postgres.CreateDbContext())
        {
            await db.Database.OpenConnectionAsync(Ct);
            await db.Database.ExecuteSqlRawAsync("SET enable_indexscan = off; SET enable_bitmapscan = off", Ct);

            var rowOrder = await db.Database
                .SqlQuery<Guid>($"SELECT seat_id AS \"Value\" FROM hold_items WHERE hold_id = {hold.Id}")
                .ToListAsync(Ct);
            rowOrder.SequenceEqual(rowOrder.Order()).ShouldBeFalse("precondition: the rows must come back out of seat order");

            var loaded = await db.Holds.SingleAsync(h => h.Id == hold.Id, Ct);
            loaded.Items.ShouldBe(hold.Items, "Items are in seat order whatever the row order");
            loaded.Release(await LoadSeatsAsync(db, loaded), Now.AddMinutes(1)).Value();
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateDbContext();
        (await read.Holds.SingleAsync(h => h.Id == hold.Id, Ct)).Status.ShouldBe(HoldStatus.Released);
    }

    [Fact]
    public async Task Payment_started_on_a_loaded_booking_is_inserted_next_to_the_first()
    {
        var seeded = await SaveAsync(postgres);
        var booking = await StartCheckoutAsync(seeded, seeded.Customer);
        var declinedAt = Now.AddMinutes(2);

        await using (var db = postgres.CreateDbContext())
        {
            var loaded = await db.Bookings.Include(static b => b.Payments).SingleAsync(b => b.Id == booking.Id, Ct);
            loaded.RecordDecline(loaded.Payments.Single(), "card_declined", declinedAt);
            loaded.StartPayment(declinedAt);
            await db.SaveChangesAsync(Ct);
        }

        await using var read = postgres.CreateDbContext();
        var reloaded = await read.Bookings.Include(static b => b.Payments).SingleAsync(b => b.Id == booking.Id, Ct);
        reloaded.ShouldSatisfyAllConditions(
            () => reloaded.HoldId.ShouldBe(booking.HoldId),
            () => reloaded.Status.ShouldBe(BookingStatus.PendingPayment),
            () => reloaded.Total.ShouldBe(Money.Create(4500, "EUR").Value()),
            () => reloaded.CreatedAt.ShouldBe(booking.CreatedAt),
            () => reloaded.ConfirmedAt.ShouldBeNull(),
            () => reloaded.Version.ShouldNotBe(0u));
        reloaded.Payments.OrderBy(static p => p.CreatedAt).Select(static p => (p.Status, p.FailureCode, p.Amount))
            .ShouldBe([
                (PaymentStatus.Declined, "card_declined", booking.Total),
                (PaymentStatus.Pending, null, booking.Total),
            ]);
        reloaded.Payments.ShouldAllBe(static p => p.ProviderKey == p.Id.ToString());
    }

    [Fact]
    public async Task Seat_version_follows_xmin_across_an_update()
    {
        var seeded = await SaveAsync(postgres, seatCount: 1);
        await using var db = postgres.CreateDbContext();
        var seat = await db.Seats.SingleAsync(s => s.Id == seeded.Seats[0].Id, Ct);
        var before = seat.Version;

        await PlaceHoldAsync(db, seeded, seeded.Customer, [seat]);

        await using var read = postgres.CreateDbContext();
        var after = (await read.Seats.SingleAsync(s => s.Id == seat.Id, Ct)).Version;
        after.ShouldNotBe(before);
        seat.Version.ShouldBe(after, "SaveChanges reads the new xmin back into the tracked seat");
    }

    [Fact]
    public async Task Hold_on_a_seat_changed_since_it_was_read_fails_and_writes_nothing()
    {
        var seeded = await SaveAsync(postgres, seatCount: 1);
        var bob = NewCustomer();
        await using (var db = postgres.CreateDbContext())
        {
            db.Users.Add(bob);
            await db.SaveChangesAsync(Ct);
        }

        // Alice and Bob both read the free seat at the same version.
        await using var alice = postgres.CreateDbContext();
        await using var bobs = postgres.CreateDbContext();
        var aliceSeats = await LoadSeatsAsync(alice, seeded.Event.Id);
        var bobSeats = await LoadSeatsAsync(bobs, seeded.Event.Id);

        await PlaceHoldAsync(alice, seeded, seeded.Customer, aliceSeats);
        var lost = PlaceHoldAsync(bobs, seeded, bob, bobSeats);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(lost);
        await using var read = postgres.CreateDbContext();
        (await read.Holds.AnyAsync(h => h.UserId == bob.Id, Ct)).ShouldBeFalse("the losing hold row is rolled back");
    }

    private async Task<Hold> PlaceHoldAsync(Seeded seeded, User user, int seatCount)
    {
        await using var db = postgres.CreateDbContext();
        var seats = (await LoadSeatsAsync(db, seeded.Event.Id)).Take(seatCount).ToList();
        return await PlaceHoldAsync(db, seeded, user, seats);
    }

    private async Task<Booking> StartCheckoutAsync(Seeded seeded, User user)
    {
        var hold = await PlaceHoldAsync(seeded, user, seatCount: 1);
        var checkoutAt = Now.AddMinutes(1);

        await using var db = postgres.CreateDbContext();
        var loaded = await db.Holds.SingleAsync(h => h.Id == hold.Id, Ct);
        loaded.BeginCheckout(await LoadSeatsAsync(db, loaded), Policy, checkoutAt).Value();
        var booking = Booking.Create(loaded, checkoutAt);
        booking.StartPayment(checkoutAt);
        db.Bookings.Add(booking);
        await db.SaveChangesAsync(Ct);
        return booking;
    }

    private static async Task<Hold> PlaceHoldAsync(AppDbContext db, Seeded seeded, User user, IReadOnlyCollection<Seat> seats)
    {
        var @event = await db.Events.SingleAsync(e => e.Id == seeded.Event.Id, Ct);
        var hold = Hold.Create(user.Id, @event, seats, Policy, Now).Value();
        db.Holds.Add(hold);
        await db.SaveChangesAsync(Ct);
        return hold;
    }

    private static Task<List<Seat>> LoadSeatsAsync(AppDbContext db, Guid eventId) =>
        db.Seats.Where(s => s.EventId == eventId).OrderBy(static s => s.Id).ToListAsync(Ct);

    private static Task<List<Seat>> LoadSeatsAsync(AppDbContext db, Hold hold)
    {
        var seatIds = hold.Items.Select(static item => item.SeatId).ToList();
        return db.Seats.Where(s => seatIds.Contains(s.Id)).OrderBy(static s => s.Id).ToListAsync(Ct);
    }
}
