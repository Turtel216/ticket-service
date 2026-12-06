using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;

namespace Ticketing.IntegrationTests.Persistence;

/// <summary>An on-sale event with seats and a customer, already saved. Every run gets fresh IDs and email.</summary>
internal sealed record Seeded(Event Event, IReadOnlyList<Seat> Seats, User Customer)
{
    /// <summary>Whole seconds, so values survive PostgreSQL's microsecond timestamps unchanged.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 12, 4, 15, 0, 0, TimeSpan.Zero);

    public static HoldPolicy Policy => HoldPolicy.Default;

    public static async Task<Seeded> SaveAsync(PostgresFixture postgres, int seatCount = 3)
    {
        var @event = Event.Create("Concert", "Arena", Now.AddDays(30), Now).Value();
        @event.Publish(Now).Value();
        IReadOnlyList<Seat> seats =
        [
            .. Enumerable.Range(1, seatCount).Select(number => Seat.Create(
                @event.Id, SeatLabel.Create("A", "1", number).Value(), Money.Create(4500, "EUR").Value(), Now)),
        ];
        var customer = NewCustomer();

        await using var db = postgres.CreateDbContext();
        db.Events.Add(@event);
        db.Seats.AddRange(seats);
        db.Users.Add(customer);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return new Seeded(@event, seats, customer);
    }

    public static User NewCustomer() =>
        User.Register(Email.Create($"customer-{Guid.NewGuid():N}@example.com").Value(), "hash", UserRole.Customer, Now);
}

internal static class ResultExtensions
{
    public static T Value<T>(this Result<T> result) =>
        result.Match(
            static value => value,
            static error => throw new ShouldAssertException($"Expected a success but got {error.Code}: {error.Message}"));
}
