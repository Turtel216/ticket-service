using Ticketing.Domain.Events;

namespace Ticketing.Application.Events;

/// <summary>One event, with how many of its seats a buyer could hold right now.</summary>
public sealed record EventDetails(
    Guid Id, string Name, string Venue, DateTimeOffset StartsAt, EventStatus Status, int AvailableSeats);
