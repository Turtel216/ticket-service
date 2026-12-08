using System.Linq.Expressions;
using Ticketing.Domain.Common;

namespace Ticketing.Domain.Events;

/// <summary>
/// One seat of an event. Its row alone answers "is it free at time t?" (<see cref="IsAvailableAt"/>),
/// because <see cref="HeldUntil"/> is copied from the hold that claims it.
/// </summary>
/// <remarks>
/// Seats change state only through <c>Hold</c>, which keeps a multi-seat hold all or nothing,
/// so the state-changing methods are internal. Their preconditions are checked by the hold
/// first; breaking one is a programming error and throws.
/// Invariants, mirrored by CHECK constraints: Held ⇔ <see cref="HoldId"/> and
/// <see cref="HeldUntil"/> are set; Sold ⇔ <see cref="BookingId"/> is set.
/// </remarks>
public sealed class Seat
{
    private Seat(Guid id, Guid eventId, SeatLabel label, Money price)
    {
        Id = id;
        EventId = eventId;
        Label = label;
        Price = price;
        Status = SeatStatus.Available;
    }

    /// <summary>For EF Core, which cannot pass complex properties to a constructor and sets every property itself.</summary>
    private Seat()
    {
        Label = null!;
        Price = null!;
    }

    public Guid Id { get; }

    public Guid EventId { get; }

    public SeatLabel Label { get; }

    public Money Price { get; }

    /// <summary>The stored status. Use <see cref="StatusAt"/> for what a reader should see.</summary>
    public SeatStatus Status { get; private set; }

    public Guid? HoldId { get; private set; }

    public DateTimeOffset? HeldUntil { get; private set; }

    public Guid? BookingId { get; private set; }

    /// <summary>Concurrency token, mapped to PostgreSQL's <c>xmin</c>; set by the database only.</summary>
    public uint Version { get; private set; }

    public static Seat Create(Guid eventId, SeatLabel label, Money price, DateTimeOffset now) =>
        new(Guid.CreateVersion7(now), eventId, label, price);

    /// <summary>
    /// The availability rule: a Held seat whose <see cref="HeldUntil"/>
    /// has passed reads as Available, whether or not the sweeper has released it yet.
    /// </summary>
    public SeatStatus StatusAt(DateTimeOffset now) =>
        Status == SeatStatus.Held && HeldUntil <= now ? SeatStatus.Available : Status;

    public bool IsAvailableAt(DateTimeOffset now) => StatusAt(now) == SeatStatus.Available;

    /// <summary>
    /// <see cref="IsAvailableAt"/> as an expression EF Core translates to SQL, for counting and
    /// finding free seats in the database. The two must agree.
    /// </summary>
    public static Expression<Func<Seat, bool>> AvailableAt(DateTimeOffset now) =>
        seat => seat.Status == SeatStatus.Available || (seat.Status == SeatStatus.Held && seat.HeldUntil <= now);

    internal bool IsHeldBy(Guid holdId) => Status == SeatStatus.Held && HoldId == holdId;

    /// <summary>Claims the seat for a hold, overwriting a lapsed hold if there is one.</summary>
    internal void PlaceHold(Guid holdId, DateTimeOffset heldUntil, DateTimeOffset now)
    {
        if (!IsAvailableAt(now))
        {
            throw new InvalidOperationException($"Seat {Id} is not available at {now:O}.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(heldUntil, now);

        Status = SeatStatus.Held;
        HoldId = holdId;
        HeldUntil = heldUntil;
    }

    /// <summary>Moves the end of this hold's claim, forward for checkout or back after a decline.</summary>
    internal void ExtendHold(Guid holdId, DateTimeOffset heldUntil)
    {
        EnsureHeldBy(holdId);
        HeldUntil = heldUntil;
    }

    /// <summary>Gives the seat back, unless another hold has taken it over in the meantime.</summary>
    internal void ReleaseFrom(Guid holdId)
    {
        if (!IsHeldBy(holdId))
        {
            return;
        }

        Status = SeatStatus.Available;
        HoldId = null;
        HeldUntil = null;
    }

    /// <summary>Sells the seat to the booking that paid for the hold. Sold is terminal.</summary>
    internal void Sell(Guid holdId, Guid bookingId)
    {
        EnsureHeldBy(holdId);

        Status = SeatStatus.Sold;
        HoldId = null;
        HeldUntil = null;
        BookingId = bookingId;
    }

    private void EnsureHeldBy(Guid holdId)
    {
        if (!IsHeldBy(holdId))
        {
            throw new InvalidOperationException($"Seat {Id} is not held by hold {holdId}.");
        }
    }
}
