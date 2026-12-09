namespace Ticketing.Application.Events.ListEvents;

/// <summary>Events in start order. <see cref="NextCursor"/> fetches the page after this one; null on the last page.</summary>
public sealed record EventPage(IReadOnlyList<EventSummary> Items, string? NextCursor);

public sealed record EventSummary(Guid Id, string Name, string Venue, DateTimeOffset StartsAt);
