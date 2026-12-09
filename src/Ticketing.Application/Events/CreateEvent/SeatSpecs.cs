using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Application.Events.CreateEvent;

/// <summary>Expands a request's sections and rows into one <see cref="SeatSpec"/> per seat.</summary>
internal static class SeatSpecs
{
    public static Result<IReadOnlyList<SeatSpec>> FromLayout(IReadOnlyList<SectionLayout> sections) =>
        sections.Sum(static section => section.Rows.Sum(static row => (long)row.SeatCount)) > CreateEventCommand.MaxSeats
            ? DomainError.Validation($"An event can have at most {CreateEventCommand.MaxSeats} seats.")
            : sections
                .SelectMany(static section => section.Rows.Select(row => (Section: section.Name, Row: row)))
                .Traverse(static row => FromRow(row.Section, row.Row))
                .Map(static rows => (IReadOnlyList<SeatSpec>)[.. rows.SelectMany(static seats => seats)]);

    private static Result<IReadOnlyList<SeatSpec>> FromRow(string section, RowLayout row) =>
        row.SeatCount < 1
            ? DomainError.Validation($"Row '{row.Name}' of section '{section}' needs at least one seat, not {row.SeatCount}")
            : row.Price.ToMoney().Bind(price => Enumerable.Range(1, row.SeatCount)
                    .Traverse(number => SeatLabel.Create(section, row.Name, number).Map(label => new SeatSpec(label, price))));
}


