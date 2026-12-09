using Ticketing.Application.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Application.Events.GetSeatMap;

/// <summary>Every seat of an event, ordered by section, row and number, as a reader sees it now.</summary>
public sealed record SeatMap(Guid EventId, IReadOnlyList<SeatMapSeat> Seats);

/// <summary>One seat, with its <see cref="Seat.StatusAt">effective status</see>: a lapsed hold reads as Available.</summary>
public sealed record SeatMapSeat(
    Guid SeatId, string Label, string Section, string Row, int Number, MoneyDto Price, SeatStatus Status)
{
    public static SeatMapSeat From(Seat seat, DateTimeOffset now) => new(
        seat.Id,
        seat.Label.ToString(),
        seat.Label.Section,
        seat.Label.Row,
        seat.Label.Number,
        MoneyDto.From(seat.Price),
        seat.StatusAt(now));
}
