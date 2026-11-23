using System.Diagnostics.CodeAnalysis;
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

    /// <summary>Holds are allowed only while the event is OnSale and has not started yet.</summary>
    public bool IsOnSaleAt(DateTimeOffset now) => Status == EventStatus.OnSale && now < StartsAt;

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
}
