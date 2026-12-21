namespace Ticketing.Application.Holds.GetHold;
/// <summary>One hold of the caller's. The caller comes from the token.</summary>
public sealed record GetHoldQuery(Guid HoldId);
