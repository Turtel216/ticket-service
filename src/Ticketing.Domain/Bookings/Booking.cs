using Ticketing.Domain.Common;
using Ticketing.Domain.Holds;

namespace Ticketing.Domain.Bookings;

/// <summary>
/// The purchase of a hold's seats, created when checkout starts. One booking per hold; a declined
/// card adds a new <see cref="Payment"/> attempt, not a new booking.
/// </summary>
/// <remarks>
/// The checkout handler drives the booking through the outcome table.
/// Every call there is decided by the handler first (it looks for <see cref="OpenPayment"/> before
/// starting a new attempt), so a call in the wrong state is a programming error and throws.
/// </remarks>
public sealed class Booking
{
    private readonly List<Payment> _payments = [];

    /// <summary>For EF Core, which cannot pass complex properties to a constructor and sets every property itself.</summary>
    private Booking() => Total = null!;
    private Booking(Guid id, Guid holdId, Guid userId, Guid eventId, Money total, DateTimeOffset createdAt)
    {
        Id = id;
        HoldId = holdId;
        UserId = userId;
        EventId = eventId;
        Total = total;
        Status = BookingStatus.PendingPayment;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid HoldId { get; }

    public Guid UserId { get; }

    public Guid EventId { get; }

    public Money Total { get; }

    public BookingStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    /// <summary>Every payment attempt, oldest first.</summary>
    public IReadOnlyList<Payment> Payments => _payments;

    /// <summary>The attempt whose outcome is not known yet, if any: ask the gateway before charging again.</summary>
    public Payment? OpenPayment => _payments.SingleOrDefault(static payment => payment.IsOpen);

    /// <summary>Concurrency token, mapped to PostgreSQL's <c>xmin</c>; set by the database only.</summary>
    public uint Version { get; private set; }

    /// <summary>Books a hold that has just begun checkout, for the hold's total.</summary>
    /// <exception cref="InvalidOperationException">The hold is not Confirming.</exception>
    public static Booking Create(Hold hold, DateTimeOffset now) =>
        hold.Status == HoldStatus.Confirming
            ? new Booking(Guid.CreateVersion7(now), hold.Id, hold.UserId, hold.EventId, hold.Total, now)
            : throw new InvalidOperationException($"Hold {hold.Id} is {hold.Status}; only a Confirming hold can be booked.");

    /// <summary>Opens a new payment attempt for the full total.</summary>
    /// <exception cref="InvalidOperationException">The booking is settled or already has an open attempt.</exception>
    public Payment StartPayment(DateTimeOffset now)
    {
        EnsurePending();
        if (OpenPayment is { } open)
        {
            throw new InvalidOperationException(
                $"Booking {Id} already has open payment {open.Id}; resolve it before charging again.");
        }

        var payment = Payment.Start(Id, Total, now);
        _payments.Add(payment);
        return payment;
    }

    /// <summary>The gateway charged the attempt: the booking is confirmed.</summary>
    public void Confirm(Payment payment, string providerPaymentId, DateTimeOffset now)
    {
        EnsurePending();
        Own(payment).Succeed(providerPaymentId, now);
        Status = BookingStatus.Confirmed;
        ConfirmedAt = now;
    }

    /// <summary>The gateway declined the attempt. The booking stays pending for another card.</summary>
    public void RecordDecline(Payment payment, string failureCode, DateTimeOffset now)
    {
        EnsurePending();
        Own(payment).Decline(failureCode, now);
    }

    /// <summary>The gateway timed out or failed: the attempt stays open until its outcome is looked up.</summary>
    public void RecordUnknownOutcome(Payment payment, DateTimeOffset now)
    {
        EnsurePending();
        Own(payment).MarkUnknown(now);
    }

    /// <summary>
    /// The attempt was charged but the hold had lost its seats, and the gateway has refunded it:
    /// the payment ends Refunded and the booking Cancelled.
    /// </summary>
    public void Refund(Payment payment, string providerPaymentId, DateTimeOffset now)
    {
        EnsurePending();
        var own = Own(payment);
        own.Succeed(providerPaymentId, now);
        own.Refund(now);
        Status = BookingStatus.Cancelled;
    }

    /// <summary>The hold expired without a successful payment.</summary>
    public void Cancel()
    {
        EnsurePending();
        if (OpenPayment is { } open)
        {
            throw new InvalidOperationException($"Booking {Id} cannot be cancelled while payment {open.Id} is open.");
        }

        Status = BookingStatus.Cancelled;
    }

    private void EnsurePending()
    {
        if (Status != BookingStatus.PendingPayment)
        {
            throw new InvalidOperationException($"Booking {Id} is already {Status}.");
        }
    }

    private Payment Own(Payment payment) =>
        _payments.Contains(payment)
            ? payment
            : throw new ArgumentException($"Payment {payment.Id} does not belong to booking {Id}.", nameof(payment));
}
