using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Ticketing.Domain.Common;

namespace Ticketing.Domain.Events;

/// <summary>
/// Something people buy seats for. Starts as a Draft, goes OnSale when published and
/// sells seats only while OnSale and before it starts.
/// </summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
    Justification = "'Event' is the domain term the code base is C# only, where it is not a keyword.")]
public sealed class Event
{
    private Event(Guid id, string name, string venue, DateTimeOffset startsAt, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        Venue = venue;
        StartsAt = startsAt;
        Status = EventStatus.Draft;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string Venue { get; }

    public DateTimeOffset StartsAt { get; }

    public EventStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public static Result<Event> Create(string name, string venue, DateTimeOffset startsAt, DateTimeOffset now) =>
        string.IsNullOrWhiteSpace(name) ? DomainError.Validation("An event needs a name.")
        : string.IsNullOrWhiteSpace(venue) ? DomainError.Validation("An event needs a venue.")
        : startsAt <= now ? DomainError.Validation($"An event must start in the future, not at {startsAt:O}.")
        : new Event(Guid.CreateVersion7(now), name.Trim(), venue.Trim(), startsAt, now);

    public Result<IReadOnlyList<Seat>> CreateSeats(IReadOnlyCollection<SeatSpec> layout, DateTimeOffset now) =>
        CheckLayout(layout) is { } error
        ? error
        : Result.Success<IReadOnlyList<Seat>>([.. layout.Select(spec => Seat.Create(Id, spec.Label, spec.Price, now))]);

    /// <summary>Holds are allowed only while the event is OnSale and has not started yet.</summary>
    public bool IsOnSaleAt(DateTimeOffset now) => Status == EventStatus.OnSale && now < StartsAt;

    /// <summary>
    /// <see cref="IsOnSaleAt"/> as an expression EF Core translates to SQL, the upcoming events a
    /// visitor can buy seats for. The two must agree.
    /// </summary>
    public static Expression<Func<Event, bool>> OnSaleAt(DateTimeOffset now) =>
        @event => @event.Status == EventStatus.OnSale && now < @event.StartsAt;

    public Result<Unit> Publish(DateTimeOffset now)
    {
        if (Status != EventStatus.Draft)
        {
            return DomainError.Validation($"Only a Draft event can be published; event {Id} is {Status}.");
        }

        if (now >= StartsAt)
        {
            return DomainError.Validation($"Event {Id} has already started.");
        }

        Status = EventStatus.OnSale;
        return Unit.Value;
    }

    /// <summary>Stops all sales for good. Closing a closed event changes nothing.</summary>
    public void Close() => Status = EventStatus.Closed;

    private static DomainError? CheckLayout(IReadOnlyCollection<SeatSpec> layout) =>
        layout.Count == 0 ? DomainError.Validation("An event needs at least one seat.")
        : DuplicateLabels(layout) is [_, ..] duplicates ? DomainError.Validation(
                $"{duplicates.Count} seat position appear more than once, such as {string.Join(", ", duplicates.Take(5))}.")
                : layout.Select(static spec => spec.Price.Currency).Distinct().Skip(1).Any()
                ? DomainError.Validation("All seats of an event must be priced in one currency")
                : null;

    private static List<SeatLabel> DuplicateLabels(IEnumerable<SeatSpec> layout) =>
        [.. layout.GroupBy(static spec => spec.Label).Where(static group => group.Skip(1).Any()).Select(static group => group.Key)];
}
