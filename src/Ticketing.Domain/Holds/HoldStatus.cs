namespace Ticketing.Domain.Holds;

/// <summary>Confirmed, Released and Expired are final.</summary>
public enum HoldStatus
{
    Active,
    Confirming,
    Confirmed,
    Released,
    Expired,
}
