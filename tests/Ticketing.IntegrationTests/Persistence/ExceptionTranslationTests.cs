using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Common;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Auth;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Persistence;

/// <summary>
/// <c>AppDbContext</c> turns the provider's write failures into Application exceptions, so handlers never
/// see EF Core's or Npgsql's types.
/// </summary>
public sealed class ExceptionTranslationTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task Writing_back_a_seat_someone_changed_since_it_was_read_is_a_concurrency_conflict()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        await using var first = CreateDbContext();
        await using var second = CreateDbContext();
        var firstHold = await PlaceHoldAsync(first, seeded);
        await PlaceHoldAsync(second, seeded);
        await first.SaveChangesAsync(Ct);

        var conflict = await Should.ThrowAsync<ConcurrencyConflictException>(() => second.SaveChangesAsync(Ct));

        conflict.InnerException.ShouldBeOfType<DbUpdateConcurrencyException>();
        await using var db = CreateDbContext();
        (await db.Holds.Select(static h => h.Id).ToListAsync(Ct)).ShouldBe([firstHold.Id]);
        (await db.Seats.Select(static s => s.HoldId).Distinct().ToListAsync(Ct)).ShouldBe([firstHold.Id]);
    }

    [Fact]
    public async Task Breaking_a_unique_index_names_the_index()
    {
        var email = Email.Create(AuthApi.NewEmail()).Value();
        await using (var db = CreateDbContext())
        {
            db.Users.Add(User.Register(email, "hash", UserRole.Customer, Now));
            await db.SaveChangesAsync(Ct);
        }

        await using var again = CreateDbContext();
        again.Users.Add(User.Register(email, "hash", UserRole.Customer, Now));

        (await Should.ThrowAsync<UniqueConstraintException>(() => again.SaveChangesAsync(Ct)))
            .Constraint.ShouldBe(UniqueIndexes.UsersEmail);
    }

    /// <summary>A new customer's hold on every seat of the event, read and placed in <paramref name="db"/>, not yet saved.</summary>
    private static async Task<Hold> PlaceHoldAsync(AppDbContext db, Seeded seeded)
    {
        var @event = await db.Events.SingleAsync(e => e.Id == seeded.Event.Id, Ct);
        var seats = await db.Seats.Where(s => s.EventId == seeded.Event.Id).OrderBy(static s => s.Id).ToListAsync(Ct);
        var customer = NewCustomer();
        var hold = Hold.Create(customer.Id, @event, seats, Policy, Now).Value();
        db.Users.Add(customer);
        db.Holds.Add(hold);
        return hold;
    }
}
