using Ticketing.Application.Common;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;

namespace Ticketing.Application.Holds;

/// <summary>
/// A hold as its owner sees it: its <see cref="Hold.StatusAt">effective status</see>, its seats in seat ID
/// order with the prices snapshotted when it was placed, and their total.
/// </summary>
public sealed record HoldDetails(
    Guid HoldId, HoldStatus Status, DateTimeOffset ExpiresAt, IReadOnlyList<HoldSeat> Seats, MoneyDto Total)
{
    /// <param name="hold">The hold.</param>
    /// <param name="seats">At least the hold's seats, for their labels.</param>
    /// <param name="now">The time the status is read at.</param>
    public static HoldDetails From(Hold hold, IEnumerable<Seat> seats, DateTimeOffset now) =>
        From(hold, seats.ToDictionary(static seat => seat.Id, static seat => seat.Label), now);

    private static HoldDetails From(Hold hold, Dictionary<Guid, SeatLabel> labels, DateTimeOffset now) => new(
        hold.Id,
        hold.StatusAt(now),
        hold.ExpiresAt,
        [.. hold.Items.Select(item => new HoldSeat(item.SeatId, labels[item.SeatId].ToString(), MoneyDto.From(item.Price)))],
        MoneyDto.From(hold.Total));
}

/// <summary>One seat of a hold, at the price it had when the hold was placed.</summary>
public sealed record HoldSeat(Guid SeatId, string Label, MoneyDto Price);
