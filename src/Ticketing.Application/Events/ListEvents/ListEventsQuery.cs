namespace Ticketing.Application.Events.ListEvents;

/// <summary>
/// One page of upcoming events. <see cref="Cursor"/> is a previous page's <c>nextCursor</c>, or null for the
/// first page; <see cref="Limit"/> is 1 to <see cref="MaxLimit"/>, <see cref="DefaultLimit"/> when left out.
/// </summary>
public sealed record ListEventsQuery(string? Cursor, int? Limit)
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 100;
}
