namespace Ticketing.Application.Holds.CreateHold;

/// <summary>Hold these seats of the event for the caller, all or none. The caller comes from the token.</summary>
public sealed record CreateHoldCommand(Guid EventId, IReadOnlyList<Guid> SeatIds);
