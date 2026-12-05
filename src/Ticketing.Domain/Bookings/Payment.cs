using Ticketing.Domain.Common;

namespace Ticketing.Domain.Bookings;

/// <summary>
/// One attempt to charge a booking. Its <see cref="ProviderKey"/> is sent to the gateway, which
/// deduplicates on it, so retrying the same attempt can never charge twice.
/// </summary>
/// <remarks>
/// Changed only through its <see cref="Booking"/>; a transition from the wrong state is a
/// programming error and throws.
/// </remarks>
public sealed class Payment
{
    private Payment(Guid id, Guid bookingId, Money amount, DateTimeOffset now)
    {
        Id = id;
        BookingId = bookingId;
        Amount = amount;
        ProviderKey = id.ToString();
        Status = PaymentStatus.Pending;
        CreatedAt = now;
        UpdatedAt = now;
    }

    /// <summary>For EF Core, which cannot pass complex properties to a constructor and sets every property itself.</summary>
    private Payment()
    {
        Amount = null!;
        ProviderKey = null!;
    }

    public Guid Id { get; }

    public Guid BookingId { get; }

    public Money Amount { get; }

    /// <summary>The idempotency key for the gateway: this attempt's own ID.</summary>
    public string ProviderKey { get; }

    public string? ProviderPaymentId { get; private set; }

    public PaymentStatus Status { get; private set; }

    public string? FailureCode { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The outcome is not known yet; at most one open attempt exists per booking.</summary>
    public bool IsOpen => Status is PaymentStatus.Pending or PaymentStatus.Unknown;

    internal static Payment Start(Guid bookingId, Money amount, DateTimeOffset now) =>
        new(Guid.CreateVersion7(now), bookingId, amount, now);

    internal void Succeed(string providerPaymentId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerPaymentId);
        EnsureOpen();
        ProviderPaymentId = providerPaymentId;
        MoveTo(PaymentStatus.Succeeded, now);
    }

    internal void Decline(string failureCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureCode);
        EnsureOpen();
        FailureCode = failureCode;
        MoveTo(PaymentStatus.Declined, now);
    }

    /// <summary>The gateway timed out or failed: the charge may or may not have happened.</summary>
    internal void MarkUnknown(DateTimeOffset now)
    {
        EnsureOpen();
        MoveTo(PaymentStatus.Unknown, now);
    }

    internal void Refund(DateTimeOffset now)
    {
        if (Status != PaymentStatus.Succeeded)
        {
            throw new InvalidOperationException($"Only a Succeeded payment can be refunded; payment {Id} is {Status}.");
        }

        MoveTo(PaymentStatus.Refunded, now);
    }

    private void EnsureOpen()
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException($"Payment {Id} is already resolved as {Status}.");
        }
    }

    private void MoveTo(PaymentStatus status, DateTimeOffset now)
    {
        Status = status;
        UpdatedAt = now;
    }
}
