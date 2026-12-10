using Microsoft.EntityFrameworkCore;
using Ticketing.IntegrationTests.Events;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Harness;

/// <summary>
/// The invariant checker finds each kind of corruption and nothing else. These tests
/// break the database on purpose, so they are not <see cref="IntegrationTest"/>s, whose after-test check would
/// fail them; they reset the database themselves, before and after.
/// </summary>
public sealed class InvariantsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static DateTimeOffset HoldsExpire => Now + Policy.Duration;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rows_the_domain_writes_break_no_invariant()
    {
        await SeedAsync();

        (await Invariants.FindViolationsAsync(postgres, Now, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_seat_held_again_after_its_first_hold_expired_breaks_no_invariant()
    {
        var seats = await SeedAsync();

        await postgres.HoldAsync(seats.EventId, [seats.Held], HoldsExpire);

        (await Invariants.FindViolationsAsync(postgres, HoldsExpire, Ct)).ShouldBeEmpty();
    }

    // {0} and {1} are seats held by two Active holds; {2} and {3} are seats sold through two Confirmed bookings.
    [Theory]
    [InlineData(1, "UPDATE holds SET status = 'Released' WHERE id = (SELECT hold_id FROM seats WHERE id = {0})")]
    [InlineData(1, "UPDATE holds SET status = 'Confirmed' WHERE id = (SELECT hold_id FROM seats WHERE id = {0})")]
    [InlineData(2, "INSERT INTO hold_items (hold_id, seat_id, price_minor, currency) SELECT hold_id, {0}, 4500, 'EUR' FROM seats WHERE id = {1}")]
    [InlineData(3, "UPDATE bookings SET status = 'Cancelled', confirmed_at = NULL WHERE id = (SELECT booking_id FROM seats WHERE id = {2})")]
    [InlineData(3, "UPDATE seats SET booking_id = (SELECT booking_id FROM seats WHERE id = {3}) WHERE id = {2}")]
    [InlineData(3, "INSERT INTO hold_items (hold_id, seat_id, price_minor, currency) SELECT b.hold_id, {2}, 4500, 'EUR' FROM bookings b JOIN seats s ON s.booking_id = b.id WHERE s.id = {3}")]
    [InlineData(4, """
        INSERT INTO payments (id, booking_id, amount_minor, currency, provider_key, provider_payment_id, status, created_at, updated_at)
        SELECT gen_random_uuid(), booking_id, 4500, 'EUR', 'second-key', 'pi_second', 'Succeeded', now(), now() FROM seats WHERE id = {2}
        """)]
    public async Task Each_kind_of_corruption_breaks_its_invariant(int invariant, string corruption)
    {
        await CorruptAsync(await SeedAsync(), corruption);

        (await Invariants.FindViolationsAsync(postgres, Now, Ct))
            .ShouldHaveSingleItem().Invariant.Number.ShouldBe(invariant);
    }

    [Theory]
    [InlineData("UPDATE holds SET status = 'Released' WHERE id = (SELECT hold_id FROM seats WHERE id = {0})")]
    [InlineData("INSERT INTO hold_items (hold_id, seat_id, price_minor, currency) SELECT hold_id, {0}, 4500, 'EUR' FROM seats WHERE id = {1}")]
    public async Task Holds_past_their_expiry_no_longer_count(string corruption)
    {
        await CorruptAsync(await SeedAsync(), corruption);

        (await Invariants.FindViolationsAsync(postgres, HoldsExpire, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_assertion_names_the_invariant_and_the_row()
    {
        var seats = await SeedAsync();
        await CorruptAsync(seats, "UPDATE holds SET status = 'Released' WHERE id = (SELECT hold_id FROM seats WHERE id = {0})");

        // Not Should.ThrowAsync: Shouldly lets its own assertion failures through instead of catching them.
        var failure = (await Record.ExceptionAsync(() => Invariants.AssertAsync(postgres, Now, Ct)))
            .ShouldBeOfType<ShouldAssertException>();

        failure.Message.ShouldContain("1. A Held seat belongs to an open hold");
        failure.Message.ShouldContain($"seat {seats.Held}");
    }

    [Fact]
    public async Task Every_integration_test_ends_by_checking_the_invariants()
    {
        await CorruptAsync(await SeedAsync(), "UPDATE holds SET status = 'Released' WHERE id = (SELECT hold_id FROM seats WHERE id = {0})");
        var test = new AnyIntegrationTest(postgres);

        (await Record.ExceptionAsync(async () => await test.DisposeAsync())).ShouldBeOfType<ShouldAssertException>();
    }

    public async ValueTask InitializeAsync() => await postgres.ResetAsync(Ct);

    public async ValueTask DisposeAsync() => await postgres.ResetAsync(CancellationToken.None);

    /// <summary>Two seats held by two Active holds and two seats sold through two Confirmed bookings, all at <see cref="Now"/>.</summary>
    private async Task<FourSeats> SeedAsync()
    {
        var seeded = await SaveAsync(postgres, seatCount: 4);
        var ids = seeded.Seats.Select(static seat => seat.Id).Order().ToList();
        await postgres.HoldAsync(seeded.Event.Id, [ids[0]], Now);
        await postgres.HoldAsync(seeded.Event.Id, [ids[1]], Now);
        await postgres.SellAsync(seeded.Event.Id, [ids[2]], Now);
        await postgres.SellAsync(seeded.Event.Id, [ids[3]], Now);
        return new FourSeats(seeded.Event.Id, ids);
    }

    private async Task CorruptAsync(FourSeats seats, string sql)
    {
        await using var db = postgres.CreateDbContext();
        await db.Database.ExecuteSqlRawAsync(sql, seats.Ids.Cast<object>(), Ct);
    }

    private sealed record FourSeats(Guid EventId, IReadOnlyList<Guid> Ids)
    {
        public Guid Held => Ids[0];
    }

    private sealed class AnyIntegrationTest(PostgresFixture postgres) : IntegrationTest(postgres);
}
