using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Domain.Tests;

/// <summary>Valid building blocks for tests, all anchored at one fixed <see cref="Now"/>.</summary>
internal static class TestData
{
    public static DateTimeOffset Now { get; } = new(2026, 12, 4, 15, 0, 0, TimeSpan.Zero);

    public static Money Eur(long amount) => Money.Create(amount, "EUR").ShouldBeSuccess();

    public static Seat NewSeat(Guid eventId, int number = 1, long price = 4500) =>
        Seat.Create(eventId, SeatLabel.Create("A", "1", number).ShouldBeSuccess(), Eur(price), Now);

    /// <summary>Seats 1 to <paramref name="count"/> of row A-1, all priced <paramref name="price"/> cents.</summary>
    public static IReadOnlyList<Seat> NewSeats(Guid eventId, int count, long price = 4500) =>
        [.. Enumerable.Range(1, count).Select(number => NewSeat(eventId, number, price))];

    public static Event DraftEvent(DateTimeOffset? startsAt = null) =>
        Event.Create("Concert", "Arena", startsAt ?? Now.AddDays(30), Now).ShouldBeSuccess();

    public static Event OnSaleEvent(DateTimeOffset? startsAt = null)
    {
        var @event = DraftEvent(startsAt);
        @event.Publish(Now).ShouldBeSuccess();
        return @event;
    }
}
