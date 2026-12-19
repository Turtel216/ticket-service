using System.Linq.Expressions;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Domain.Holds;

/// <summary>
/// Reserves 1 to <see cref="HoldPolicy.MaxSeats"/> seats of one event for one user, for a limited time.
/// Implements the hold state table and moves its seats along with it.
/// </summary>
/// <remarks>
/// Each transition returns a <see cref="Result{T}"/>; a hold in the wrong state fails with
/// <c>hold_not_active</c>. Two kinds of call are caller bugs and throw: firing a
/// time-triggered transition (<see cref="Expire"/>, <see cref="AbandonCheckout"/>) before its
/// time, and passing seats that are not exactly this hold's seats.
/// Seats are always changed in ascending ID order.
/// </remarks>
public sealed class Hold
{
    private readonly List<HoldItem> _items;

    /// <summary>For EF Core, which cannot pass navigations to a constructor; it fills every property itself.</summary>
    private Hold() => _items = [];

    private Hold(Guid id, Guid userId, Guid eventId, DateTimeOffset createdAt, DateTimeOffset expiresAt, List<HoldItem> items)
    {
        Id = id;
        UserId = userId;
        EventId = eventId;
        Status = HoldStatus.Active;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        _items = items;
    }

    public Guid Id { get; }

    public Guid UserId { get; }

    public Guid EventId { get; }

    /// <summary>
    /// The holds a user may have only one of per event.
    /// </summary>
    public static Expression<Func<Hold, bool>> Open { get; } =
        static hold => hold.Status == HoldStatus.Active || hold.Status == HoldStatus.Confirming;


    /// <summary>The stored status. Use <see cref="StatusAt"/> for what a reader should see.</summary>
    public HoldStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    /// <summary>Set while Confirming: the seats stay held until then, so expiry cannot race a payment.</summary>
    public DateTimeOffset? PaymentDeadline { get; private set; }

    /// <summary>The held seats in ascending seat ID order.</summary>
    /// <remarks>
    /// Sorted on every read rather than kept sorted. A hold loaded from the database gets its
    /// items in whatever order the rows come back. A hold has at most a handful of items.
    /// </remarks>
    public IReadOnlyList<HoldItem> Items => [.. _items.OrderBy(static item => item.SeatId)];

    public Money Total => _items.Select(static item => item.Price).Aggregate(static (sum, price) => sum + price);

    /// <summary>Concurrency token, mapped to PostgreSQL's <c>xmin</c>; set by the database only.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Places a hold on all <paramref name="seats"/> or on none. The caller still enforces, with the
    /// database's help, that the user has no other open hold for the event.
    /// </summary>
    public static Result<Hold> Create(
        Guid userId, Event @event, IReadOnlyCollection<Seat> seats, HoldPolicy policy, DateTimeOffset now) =>
        CheckCreate(@event, seats, policy, now) is { } error
            ? error
            : Place(userId, @event.Id, seats, policy, now);

    public static Result<IReadOnlyList<Guid>> SelectSeats(IReadOnlyCollection<Guid> seatIds, HoldPolicy policy) =>
        CheckSelection(seatIds, policy) is { } error
        ? error
        : Result.Success<IReadOnlyList<Guid>>([.. seatIds.Order()]);

    public Result<Unit> MakeWayForNewHold(DateTimeOffset now) => (Status, StatusAt(now)) switch
    {
        (HoldStatus.Active, HoldStatus.Expired) => Expire(now),
        (HoldStatus.Active or HoldStatus.Confirming, _) => HoldErrors.OpenHoldExists(EventId),
        _ => Unit.Value,
    };

    /// <summary>An Active hold reads as Expired once <see cref="ExpiresAt"/> passes, swept or not.</summary>
    public HoldStatus StatusAt(DateTimeOffset now) =>
        Status == HoldStatus.Active && now >= ExpiresAt ? HoldStatus.Expired : Status;

    /// <summary>Active → Released; the seats are free at once. Releasing again changes nothing.</summary>
    public Result<Unit> Release(IReadOnlyCollection<Seat> seats, DateTimeOffset now)
    {
        if (Status == HoldStatus.Released)
        {
            return Unit.Value;
        }

        if (StatusAt(now) != HoldStatus.Active)
        {
            return NotActive(now);
        }

        EnsureSeatsMatchItems(seats);
        Status = HoldStatus.Released;
        ReleaseSeats(seats);
        return Unit.Value;
    }

    /// <summary>
    /// Active → Expired, once <see cref="ExpiresAt"/> has passed. Seats are left alone: the
    /// availability rule already frees them and another hold may have taken them over.
    /// </summary>
    /// <exception cref="InvalidOperationException">The hold has not expired yet.</exception>
    public Result<Unit> Expire(DateTimeOffset now)
    {
        if (Status != HoldStatus.Active)
        {
            return NotActive(now);
        }

        if (now < ExpiresAt)
        {
            throw new InvalidOperationException($"Hold {Id} runs until {ExpiresAt:O}; it cannot expire at {now:O}.");
        }

        Status = HoldStatus.Expired;
        return Unit.Value;
    }

    /// <summary>
    /// Active → Confirming. The payment deadline is the later of <see cref="ExpiresAt"/> and
    /// now plus the payment window, and every seat stays held until it.
    /// </summary>
    public Result<Unit> BeginCheckout(IReadOnlyCollection<Seat> seats, HoldPolicy policy, DateTimeOffset now)
    {
        if (StatusAt(now) != HoldStatus.Active)
        {
            return NotActive(now);
        }

        EnsureSeatsMatchItems(seats);
        var deadline = PaymentDeadlineFor(ExpiresAt, policy, now);
        Status = HoldStatus.Confirming;
        PaymentDeadline = deadline;
        ExtendSeats(seats, deadline);
        return Unit.Value;
    }

    /// <summary>
    /// Confirming → Confirmed after a successful payment: the seats are sold to the booking.
    /// Fails, changing nothing, if another hold has taken a seat since the payment deadline passed.
    /// </summary>
    public Result<Unit> Confirm(IReadOnlyCollection<Seat> seats, Guid bookingId)
    {
        if (Status != HoldStatus.Confirming)
        {
            return NotActive(Status);
        }

        EnsureSeatsMatchItems(seats);
        var lost = seats.Where(seat => !seat.IsHeldBy(Id)).Select(static seat => seat.Id).Order().ToList();
        if (lost.Count > 0)
        {
            return HoldErrors.SeatsLost(Id, lost);
        }

        Status = HoldStatus.Confirmed;
        foreach (var seat in InIdOrder(seats))
        {
            seat.Sell(Id, bookingId);
        }

        return Unit.Value;
    }

    /// <summary>
    /// After a declined payment: back to Active with the seats held until <see cref="ExpiresAt"/>
    /// if time is left, so the customer can try another card; otherwise Expired with the seats released.
    /// </summary>
    /// <returns>The status the hold moved to.</returns>
    public Result<HoldStatus> DeclinePayment(IReadOnlyCollection<Seat> seats, DateTimeOffset now)
    {
        if (Status != HoldStatus.Confirming)
        {
            return NotActive(Status);
        }

        EnsureSeatsMatchItems(seats);
        if (now < ExpiresAt)
        {
            Status = HoldStatus.Active;
            PaymentDeadline = null;
            ExtendSeats(seats, ExpiresAt);
        }
        else
        {
            Status = HoldStatus.Expired;
            ReleaseSeats(seats);
        }

        return Status;
    }

    /// <summary>
    /// Confirming → Expired when the reconciler finds no successful payment after the payment
    /// deadline. Seats still carrying this hold are released.
    /// </summary>
    /// <exception cref="InvalidOperationException">The payment deadline has not passed yet.</exception>
    public Result<Unit> AbandonCheckout(IReadOnlyCollection<Seat> seats, DateTimeOffset now)
    {
        if (Status != HoldStatus.Confirming)
        {
            return NotActive(Status);
        }

        if (now < PaymentDeadline)
        {
            throw new InvalidOperationException($"Hold {Id} may still be paid until {PaymentDeadline:O}.");
        }

        EnsureSeatsMatchItems(seats);
        Status = HoldStatus.Expired;
        ReleaseSeats(seats);
        return Unit.Value;
    }

    private static DateTimeOffset PaymentDeadlineFor(DateTimeOffset expiresAt, HoldPolicy policy, DateTimeOffset now) =>
        now + policy.PaymentWindow > expiresAt ? now + policy.PaymentWindow : expiresAt;

    private static DomainError? CheckCreate(
        Event @event, IReadOnlyCollection<Seat> seats, HoldPolicy policy, DateTimeOffset now) =>
        CheckSelection([.. seats.Select(static seat => seat.Id)], policy)
        ?? (seats.Any(seat => seat.EventId != @event.Id)
            ? DomainError.Validation($"Every seat of a hold must belong to event {@event.Id}.")
        : !@event.IsOnSaleAt(now)
            ? HoldErrors.EventNotOnSale(@event.Id)
        : seats.Select(static seat => seat.Price.Currency).Distinct().Skip(1).Any()
            ? DomainError.Validation("All seats of a hold must be priced in one currency.")
        : UnavailableSeatIds(seats, now) is { Count: > 0 } unavailable
            ? new SeatsUnavailableError(unavailable)
        : null);

    private static DomainError? CheckSelection(IReadOnlyCollection<Guid> seatIds, HoldPolicy policy) =>
        seatIds.Count < 1 || seatIds.Count > policy.MaxSeats
            ? DomainError.Validation($"A hold takes 1 to {policy.MaxSeats} seats, not {seatIds.Count}.")
        : seatIds.Distinct().Count() != seatIds.Count
            ? DomainError.Validation("A hold cannot list the same seat twice.")
         : null;

    private static List<Guid> UnavailableSeatIds(IEnumerable<Seat> seats, DateTimeOffset now) =>
        [.. seats.Where(seat => !seat.IsAvailableAt(now)).Select(static seat => seat.Id).Order()];

    private static Hold Place(
        Guid userId, Guid eventId, IReadOnlyCollection<Seat> seats, HoldPolicy policy, DateTimeOffset now)
    {
        var ordered = InIdOrder(seats).ToList();
        var hold = new Hold(
            Guid.CreateVersion7(now), userId, eventId, now, now + policy.Duration,
            [.. ordered.Select(static seat => new HoldItem(seat.Id, seat.Price))]);

        foreach (var seat in ordered)
        {
            seat.PlaceHold(hold.Id, hold.ExpiresAt, now);
        }

        return hold;
    }

    private static IOrderedEnumerable<Seat> InIdOrder(IEnumerable<Seat> seats) => seats.OrderBy(static seat => seat.Id);

    private DomainError NotActive(DateTimeOffset now) => NotActive(StatusAt(now));

    private DomainError NotActive(HoldStatus status) => HoldErrors.NotActive(Id, status);

    private void EnsureSeatsMatchItems(IReadOnlyCollection<Seat> seats)
    {
        // Items are stored in ascending seat ID order.
        if (!seats.Select(static seat => seat.Id).Order().SequenceEqual(Items.Select(static item => item.SeatId)))
        {
            throw new ArgumentException($"The seats passed are not exactly the seats of hold {Id}.", nameof(seats));
        }
    }

    private void ExtendSeats(IEnumerable<Seat> seats, DateTimeOffset heldUntil)
    {
        foreach (var seat in InIdOrder(seats))
        {
            seat.ExtendHold(Id, heldUntil);
        }
    }

    private void ReleaseSeats(IEnumerable<Seat> seats)
    {
        foreach (var seat in InIdOrder(seats))
        {
            seat.ReleaseFrom(Id);
        }
    }
}
