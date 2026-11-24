using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Holds;

internal sealed record HoldScenario(Event Event, IReadOnlyList<Seat> Seats, Hold Hold);

/// <summary>Holds arranged in each state of the hold state table, all placed at <see cref="TestData.Now"/>.</summary>
internal static class HoldScenarios
{
    public static HoldPolicy Policy => HoldPolicy.Default;

    public static Guid UserId { get; } = Guid.CreateVersion7(Now);

    public static Guid BookingId { get; } = Guid.CreateVersion7(Now);

    /// <summary>When a hold placed at <see cref="TestData.Now"/> expires: ten minutes later.</summary>
    public static DateTimeOffset ExpiresAt => Now + Policy.Duration;

    public static HoldScenario Active(int seatCount = 2)
    {
        var @event = OnSaleEvent();
        var seats = NewSeats(@event.Id, seatCount);
        var hold = Hold.Create(UserId, @event, seats, Policy, Now).ShouldBeSuccess();
        return new HoldScenario(@event, seats, hold);
    }

    public static HoldScenario Confirming(DateTimeOffset? checkoutAt = null)
    {
        var scenario = Active();
        scenario.Hold.BeginCheckout(scenario.Seats, Policy, checkoutAt ?? Now.AddMinutes(1)).ShouldBeSuccess();
        return scenario;
    }

    public static HoldScenario InState(HoldStatus status)
    {
        switch (status)
        {
            case HoldStatus.Active:
                return Active();
            case HoldStatus.Confirming:
                return Confirming();
            case HoldStatus.Confirmed:
                var confirmed = Confirming();
                confirmed.Hold.Confirm(confirmed.Seats, BookingId).ShouldBeSuccess();
                return confirmed;
            case HoldStatus.Released:
                var released = Active();
                released.Hold.Release(released.Seats, Now.AddMinutes(1)).ShouldBeSuccess();
                return released;
            case HoldStatus.Expired:
                var expired = Active();
                expired.Hold.Expire(ExpiresAt).ShouldBeSuccess();
                return expired;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, null);
        }
    }
}
