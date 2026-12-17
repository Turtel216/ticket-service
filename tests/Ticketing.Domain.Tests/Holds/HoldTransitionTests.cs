using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using static Ticketing.Domain.Tests.Holds.HoldScenarios;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Holds;

/// <summary>Every row of the hold state table after creation, with its guard.</summary>
public sealed class HoldTransitionTests
{
    private static readonly Guid _otherUserId = Guid.CreateVersion7(Now);


    [Fact]
    public void Releasing_an_active_hold_frees_its_seats_at_once()
    {
        var (_, seats, hold) = Active();

        hold.Release(seats, Now.AddMinutes(1)).ShouldBeSuccess();

        hold.Status.ShouldBe(HoldStatus.Released);
        seats.ShouldAllBe(static seat => seat.Status == SeatStatus.Available && seat.HoldId == null);
    }

    [Fact]
    public void Releasing_twice_is_harmless()
    {
        var (_, seats, hold) = InState(HoldStatus.Released);

        hold.Release(seats, Now.AddMinutes(2)).ShouldBeSuccess();

        hold.Status.ShouldBe(HoldStatus.Released);
    }

    [Fact]
    public void Releasing_a_hold_past_its_expiry_is_refused()
    {
        var (_, seats, hold) = Active();

        hold.Release(seats, ExpiresAt).ShouldBeFailure(ErrorCodes.HoldNotActive).Message.ShouldContain("Expired");
        hold.Status.ShouldBe(HoldStatus.Active);
    }

    [Fact]
    public void Releasing_a_hold_in_checkout_is_refused()
    {
        var (_, seats, hold) = Confirming();

        hold.Release(seats, Now.AddMinutes(2)).ShouldBeFailure(ErrorCodes.HoldNotActive);
        seats.ShouldAllBe(seat => seat.HoldId == hold.Id);
    }

    [Fact]
    public void Passing_seats_that_are_not_the_holds_own_throws()
    {
        var (_, seats, hold) = Active(seatCount: 2);

        Should.Throw<ArgumentException>(() => hold.Release([seats[0]], Now.AddMinutes(1)));
        hold.Status.ShouldBe(HoldStatus.Active);
    }


    [Fact]
    public void Expiring_marks_the_hold_expired_and_leaves_the_seats_to_the_availability_rule()
    {
        var (_, seats, hold) = Active();

        hold.Expire(ExpiresAt).ShouldBeSuccess();

        hold.Status.ShouldBe(HoldStatus.Expired);
        seats.ShouldAllBe(seat => seat.Status == SeatStatus.Held && seat.IsAvailableAt(ExpiresAt));
    }

    [Fact]
    public void Expiring_before_ExpiresAt_throws() =>
        Should.Throw<InvalidOperationException>(() => Active().Hold.Expire(ExpiresAt.AddTicks(-1)));

    [Fact]
    public void Expiring_a_hold_in_checkout_is_refused() =>
        Confirming().Hold.Expire(ExpiresAt).ShouldBeFailure(ErrorCodes.HoldNotActive);

    [Fact]
    public void A_lapsed_hold_expires_to_make_way_for_the_owners_next_hold()
    {
        var (_, seats, hold) = Active();

        hold.MakeWayForNewHold(ExpiresAt).ShouldBeSuccess();

        hold.Status.ShouldBe(HoldStatus.Expired);
        seats.ShouldAllBe(seat => seat.HoldId == hold.Id, "the availability rule frees them; Expire leaves them alone");
    }

    [Fact]
    public void A_hold_in_checkout_refuses_the_owners_next_hold_even_past_its_expiry()
    {
        var hold = Confirming(checkoutAt: ExpiresAt.AddSeconds(-1)).Hold;

        hold.MakeWayForNewHold(ExpiresAt.AddSeconds(30)).ShouldBeFailure(ErrorCodes.OpenHoldExists);
        hold.Status.ShouldBe(HoldStatus.Confirming);
    }

    [Theory]
    [InlineData(HoldStatus.Confirmed)]
    [InlineData(HoldStatus.Released)]
    [InlineData(HoldStatus.Expired)]
    public void A_closed_hold_is_not_in_the_way_of_the_owners_next_hold(HoldStatus closed)
    {
        var hold = InState(closed).Hold;

        hold.MakeWayForNewHold(Now.AddMinutes(5)).ShouldBeSuccess();
        hold.Status.ShouldBe(closed);
    }


    [Fact]
    public void Checkout_moves_the_hold_to_confirming_and_holds_its_seats_until_the_payment_deadline()
    {
        var (_, seats, hold) = Confirming(checkoutAt: Now.AddMinutes(1));

        hold.Status.ShouldBe(HoldStatus.Confirming);
        hold.PaymentDeadline.ShouldBe(ExpiresAt);
        seats.ShouldAllBe(seat => seat.HoldId == hold.Id && seat.HeldUntil == hold.PaymentDeadline);
    }

    [Theory]
    [InlineData(60, 600)]
    [InlineData(480, 600)]
    [InlineData(570, 690)]
    public void Payment_deadline_is_the_later_of_expiry_and_the_payment_window(
        int checkoutAtSecond, int expectedDeadlineSecond) =>
        Confirming(checkoutAt: Now.AddSeconds(checkoutAtSecond)).Hold.PaymentDeadline
            .ShouldBe(Now.AddSeconds(expectedDeadlineSecond));

    [Fact]
    public void Checkout_in_the_last_second_keeps_the_seats_past_the_original_expiry()
    {
        var (@event, seats, _) = Confirming(checkoutAt: ExpiresAt.AddSeconds(-1));

        seats.ShouldAllBe(seat => !seat.IsAvailableAt(ExpiresAt.AddMinutes(1)));
        Hold.Create(_otherUserId, @event, seats, Policy, ExpiresAt.AddMinutes(1))
            .ShouldBeFailure(ErrorCodes.SeatsUnavailable);
    }

    [Fact]
    public void Checkout_after_expiry_is_refused()
    {
        var (_, seats, hold) = Active();

        hold.BeginCheckout(seats, Policy, ExpiresAt).ShouldBeFailure(ErrorCodes.HoldNotActive);
        hold.PaymentDeadline.ShouldBeNull();
    }

    [Fact]
    public void Second_checkout_of_the_same_hold_is_refused()
    {
        var (_, seats, hold) = Confirming();

        hold.BeginCheckout(seats, Policy, Now.AddMinutes(2)).ShouldBeFailure(ErrorCodes.HoldNotActive);
    }


    [Fact]
    public void Successful_payment_confirms_the_hold_and_sells_its_seats()
    {
        var (_, seats, hold) = Confirming();

        hold.Confirm(seats, BookingId).ShouldBeSuccess();

        hold.Status.ShouldBe(HoldStatus.Confirmed);
        seats.ShouldAllBe(static seat => seat.Status == SeatStatus.Sold && seat.BookingId == BookingId);
    }

    [Fact]
    public void Confirming_a_hold_that_never_began_checkout_is_refused()
    {
        var (_, seats, hold) = Active();

        hold.Confirm(seats, BookingId).ShouldBeFailure(ErrorCodes.HoldNotActive);
        seats.ShouldAllBe(static seat => seat.Status == SeatStatus.Held);
    }

    [Fact]
    public void Payment_after_another_hold_took_a_seat_is_refused_and_sells_nothing()
    {
        var (@event, seats, hold) = Confirming(checkoutAt: Now.AddMinutes(1));
        var afterDeadline = hold.PaymentDeadline!.Value;
        Hold.Create(_otherUserId, @event, [seats[0]], Policy, afterDeadline).ShouldBeSuccess();

        hold.Confirm(seats, BookingId).ShouldBeFailure(ErrorCodes.HoldNotActive).Message.ShouldContain(seats[0].Id.ToString());

        hold.Status.ShouldBe(HoldStatus.Confirming);
        seats.ShouldAllBe(static seat => seat.Status == SeatStatus.Held);
        seats[1].HoldId.ShouldBe(hold.Id);
    }


    [Fact]
    public void Decline_with_time_left_reopens_the_hold_until_its_original_expiry()
    {
        var (_, seats, hold) = Confirming(checkoutAt: ExpiresAt.AddSeconds(-30));

        hold.DeclinePayment(seats, ExpiresAt.AddSeconds(-20)).ShouldBeSuccess().ShouldBe(HoldStatus.Active);

        hold.Status.ShouldBe(HoldStatus.Active);
        hold.PaymentDeadline.ShouldBeNull();
        seats.ShouldAllBe(seat => seat.HoldId == hold.Id && seat.HeldUntil == ExpiresAt);
    }

    [Fact]
    public void Decline_after_expiry_expires_the_hold_and_releases_its_seats()
    {
        var (_, seats, hold) = Confirming(checkoutAt: ExpiresAt.AddSeconds(-30));

        hold.DeclinePayment(seats, ExpiresAt.AddSeconds(30)).ShouldBeSuccess().ShouldBe(HoldStatus.Expired);

        hold.Status.ShouldBe(HoldStatus.Expired);
        seats.ShouldAllBe(static seat => seat.Status == SeatStatus.Available);
    }

    [Fact]
    public void Declining_a_hold_that_is_not_in_checkout_is_refused()
    {
        var (_, seats, hold) = Active();

        hold.DeclinePayment(seats, Now.AddMinutes(1)).ShouldBeFailure(ErrorCodes.HoldNotActive);
    }


    [Fact]
    public void Abandoned_checkout_expires_after_the_payment_deadline_and_releases_its_seats()
    {
        var (_, seats, hold) = Confirming();

        hold.AbandonCheckout(seats, hold.PaymentDeadline!.Value).ShouldBeSuccess();

        hold.Status.ShouldBe(HoldStatus.Expired);
        seats.ShouldAllBe(static seat => seat.Status == SeatStatus.Available);
    }

    [Fact]
    public void Abandoned_checkout_leaves_a_seat_another_hold_has_taken()
    {
        var (@event, seats, hold) = Confirming();
        var afterDeadline = hold.PaymentDeadline!.Value;
        var newHold = Hold.Create(_otherUserId, @event, [seats[0]], Policy, afterDeadline).ShouldBeSuccess();

        hold.AbandonCheckout(seats, afterDeadline).ShouldBeSuccess();

        (seats[0].HoldId, seats[1].Status).ShouldBe((newHold.Id, SeatStatus.Available));
    }

    [Fact]
    public void Abandoning_a_checkout_before_its_payment_deadline_throws()
    {
        var (_, seats, hold) = Confirming();

        Should.Throw<InvalidOperationException>(() => hold.AbandonCheckout(seats, hold.PaymentDeadline!.Value.AddTicks(-1)));
    }

    [Fact]
    public void Abandoning_a_hold_that_is_not_in_checkout_is_refused()
    {
        var (_, seats, hold) = Active();

        hold.AbandonCheckout(seats, ExpiresAt.AddHours(1)).ShouldBeFailure(ErrorCodes.HoldNotActive);
    }

    // Final states

    public static TheoryData<HoldStatus, string> FinalStateTransitions() =>
        [.. from status in new[] { HoldStatus.Confirmed, HoldStatus.Released, HoldStatus.Expired }
            from transition in _transitions.Keys
            where (status, transition) is not (HoldStatus.Released, nameof(Hold.Release))
            select (status, transition)];

    [Theory]
    [MemberData(nameof(FinalStateTransitions))]
    public void Final_state_refuses_every_transition(HoldStatus finalStatus, string transition)
    {
        var scenario = InState(finalStatus);

        _transitions[transition](scenario, Now.AddHours(1)).ShouldBeFailure(ErrorCodes.HoldNotActive);
        scenario.Hold.Status.ShouldBe(finalStatus);
    }

    private static readonly Dictionary<string, Func<HoldScenario, DateTimeOffset, Result<Unit>>> _transitions = new()
    {
        [nameof(Hold.Release)] = static (s, at) => s.Hold.Release(s.Seats, at),
        [nameof(Hold.Expire)] = static (s, at) => s.Hold.Expire(at),
        [nameof(Hold.BeginCheckout)] = static (s, at) => s.Hold.BeginCheckout(s.Seats, Policy, at),
        [nameof(Hold.Confirm)] = static (s, _) => s.Hold.Confirm(s.Seats, BookingId),
        [nameof(Hold.DeclinePayment)] = static (s, at) => s.Hold.DeclinePayment(s.Seats, at).Map(static _ => Unit.Value),
        [nameof(Hold.AbandonCheckout)] = static (s, at) => s.Hold.AbandonCheckout(s.Seats, at),
    };
}
