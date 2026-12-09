using System.ComponentModel.DataAnnotations;
using Ticketing.Application.Common;

namespace Ticketing.Application.Events.CreateEvent;

/// <summary>
/// A new event and its seat layout: sections of rows, each row numbering its seats from 1 and
/// pricing them alike. Up to <see cref="MaxSeats"/> seats, all in one currency.
/// </summary>
public sealed record CreateEventCommand(
    [Required] string Name,
    [Required] string Venue,
    DateTimeOffset StartsAt,
    [Required] IReadOnlyList<SectionLayout> Sections)
{
    /// <summary>The most seats one event can have, so one request cannot ask for millions of rows.</summary>
    public const int MaxSeats = 10_000;
}

public sealed record SectionLayout([Required] string Name, [Required] IReadOnlyList<RowLayout> Rows);

/// <summary>Seats 1 to <see cref="SeatCount"/> of one row, each at <see cref="Price"/>.</summary>
public sealed record RowLayout([Required] string Name, int SeatCount, [Required] MoneyDto Price);
