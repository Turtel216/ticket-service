namespace Ticketing.Domain.Bookings;

/// <summary>Pending and Unknown are open: the outcome is not known yet.</summary>
public enum PaymentStatus
{
    Pending,
    Succeeded,
    Declined,
    Unknown,
    Refunded,
}
