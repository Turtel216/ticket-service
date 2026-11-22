using Ticketing.Domain.Common;

namespace Ticketing.Domain.Events;

/// <summary>Where a seat is: section, row and number, shown as <c>A-1-1</c>.</summary>
public sealed record SeatLabel
{
    private SeatLabel(string section, string row, int number)
    {
        Section = section;
        Row = row;
        Number = number;
    }

    public string Section { get; }

    public string Row { get; }

    public int Number { get; }

    public static Result<SeatLabel> Create(string section, string row, int number) =>
        string.IsNullOrWhiteSpace(section) ? DomainError.Validation("A seat needs a section.")
        : string.IsNullOrWhiteSpace(row) ? DomainError.Validation("A seat needs a row.")
        : number < 1 ? DomainError.Validation($"Seat number {number} must be 1 or more.")
        : new SeatLabel(section.Trim(), row.Trim(), number);

    public override string ToString() => $"{Section}-{Row}-{Number}";
}
