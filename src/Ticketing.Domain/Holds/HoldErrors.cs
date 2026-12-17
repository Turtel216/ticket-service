using Ticketing.Domain.Common;

namespace Ticketing.Domain.Holds;

public static class HoldErrors
{
    public static DomainError NotActive(Guid holdId, HoldStatus status) =>
        new(ErrorCodes.HoldNotActive, $"Hold {holdId} is {status}.");

    /// <summary>A payment succeeded, but another hold took some seats after the payment deadline.</summary>
    public static DomainError SeatsLost(Guid holdId, IEnumerable<Guid> seatIds) =>
        new(ErrorCodes.HoldNotActive, $"Hold {holdId} no longer holds seats {string.Join(", ", seatIds)}.");

    public static DomainError EventNotOnSale(Guid eventId) =>
        new(ErrorCodes.EventNotOnSale, $"Event {eventId} is not on sale.");

    /// <summary>The user already has an active or confirming hold for the event.</summary>
    public static DomainError OpenHoldExists(Guid eventId) =>
        new(ErrorCodes.OpenHoldExists, $"You already have an open hold for event {eventId}.");
}

/// <summary>Some requested seats are held or sold, the client can grey out exactly these and retry.</summary>
public sealed record SeatsUnavailableError(IReadOnlyList<Guid> SeatIds)
    : DomainError(ErrorCodes.SeatsUnavailable, $"Seats {string.Join(", ", SeatIds)} are not available.");
