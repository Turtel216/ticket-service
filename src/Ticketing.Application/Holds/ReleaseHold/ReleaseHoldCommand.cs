namespace Ticketing.Application.Holds.ReleaseHold;

/// <summary>Release one of the caller's holds early. The caller comes from the token.</summary>
public sealed record ReleaseHoldCommand(Guid HoldId);
