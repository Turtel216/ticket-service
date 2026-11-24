using Ticketing.Domain.Bookings;
using static Ticketing.Domain.Tests.Holds.HoldScenarios;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Bookings;

/// <summary>The booking and payment writes of the checkout outcome table.</summary>
public sealed class BookingTests
{
    private static readonly DateTimeOffset _checkoutAt = Now.AddMinutes(1);
    private static readonly DateTimeOffset _later = Now.AddMinutes(2);

    [Fact]
    public void Booking_of_a_confirming_hold_is_pending_for_the_holds_total()
    {
        var hold = Confirming().Hold;

        var booking = Booking.Create(hold, _checkoutAt);

        booking.ShouldSatisfyAllConditions(
            () => booking.Status.ShouldBe(BookingStatus.PendingPayment),
            () => (booking.HoldId, booking.UserId, booking.EventId).ShouldBe((hold.Id, hold.UserId, hold.EventId)),
            () => booking.Total.ShouldBe(hold.Total),
            () => booking.Total.ShouldBe(Eur(9000)),
            () => booking.CreatedAt.ShouldBe(_checkoutAt),
            () => booking.ConfirmedAt.ShouldBeNull(),
            () => booking.Payments.ShouldBeEmpty(),
            () => booking.OpenPayment.ShouldBeNull(),
            () => booking.Id.Version.ShouldBe(7));
    }

    [Fact]
    public void Booking_a_hold_that_has_not_begun_checkout_throws() =>
        Should.Throw<InvalidOperationException>(() => Booking.Create(Active().Hold, _checkoutAt));

    [Fact]
    public void Starting_a_payment_opens_a_pending_attempt_for_the_total()
    {
        var booking = PendingBooking();

        var payment = booking.StartPayment(_checkoutAt);

        payment.ShouldSatisfyAllConditions(
            () => payment.Status.ShouldBe(PaymentStatus.Pending),
            () => payment.IsOpen.ShouldBeTrue(),
            () => payment.BookingId.ShouldBe(booking.Id),
            () => payment.Amount.ShouldBe(booking.Total),
            () => payment.ProviderKey.ShouldBe(payment.Id.ToString()),
            () => (payment.CreatedAt, payment.UpdatedAt).ShouldBe((_checkoutAt, _checkoutAt)),
            () => (payment.ProviderPaymentId, payment.FailureCode).ShouldBe((null, null)));
        booking.OpenPayment.ShouldBe(payment);
    }

    [Fact]
    public void Second_attempt_while_one_is_pending_throws()
    {
        var booking = PendingBooking();
        booking.StartPayment(_checkoutAt);

        Should.Throw<InvalidOperationException>(() => booking.StartPayment(_later));
        booking.Payments.Count.ShouldBe(1);
    }

    [Fact]
    public void Second_attempt_while_the_first_outcome_is_unknown_throws()
    {
        var booking = PendingBooking();
        booking.RecordUnknownOutcome(booking.StartPayment(_checkoutAt), _later);

        Should.Throw<InvalidOperationException>(() => booking.StartPayment(_later));
    }

    [Fact]
    public void Successful_charge_confirms_the_booking()
    {
        var booking = PendingBooking();
        var payment = booking.StartPayment(_checkoutAt);

        booking.Confirm(payment, "ch_1", _later);

        (booking.Status, booking.ConfirmedAt).ShouldBe((BookingStatus.Confirmed, _later));
        (payment.Status, payment.ProviderPaymentId, payment.UpdatedAt).ShouldBe((PaymentStatus.Succeeded, "ch_1", _later));
        booking.OpenPayment.ShouldBeNull();
    }

    [Fact]
    public void Charge_found_after_an_unknown_outcome_confirms_the_booking()
    {
        var booking = PendingBooking();
        var payment = booking.StartPayment(_checkoutAt);
        booking.RecordUnknownOutcome(payment, _later);
        booking.RecordUnknownOutcome(payment, _later.AddSeconds(5));

        booking.Confirm(payment, "ch_1", _later.AddMinutes(1));

        (booking.Status, payment.Status).ShouldBe((BookingStatus.Confirmed, PaymentStatus.Succeeded));
    }

    [Fact]
    public void Decline_keeps_the_booking_pending_so_another_card_can_be_tried()
    {
        var booking = PendingBooking();
        var declined = booking.StartPayment(_checkoutAt);

        booking.RecordDecline(declined, "card_declined", _later);
        var retry = booking.StartPayment(_later);
        booking.Confirm(retry, "ch_2", _later);

        (declined.Status, declined.FailureCode).ShouldBe((PaymentStatus.Declined, "card_declined"));
        booking.Payments.ShouldBe([declined, retry]);
        booking.Payments.Count(static p => p.Status == PaymentStatus.Succeeded).ShouldBe(1);
        booking.Status.ShouldBe(BookingStatus.Confirmed);
    }

    [Fact]
    public void Charge_for_lost_seats_is_refunded_and_cancels_the_booking()
    {
        var booking = PendingBooking();
        var payment = booking.StartPayment(_checkoutAt);

        booking.Refund(payment, "ch_1", _later);

        booking.Status.ShouldBe(BookingStatus.Cancelled);
        (payment.Status, payment.ProviderPaymentId).ShouldBe((PaymentStatus.Refunded, "ch_1"));
    }

    [Fact]
    public void Booking_whose_hold_expired_after_a_decline_is_cancelled()
    {
        var booking = PendingBooking();
        booking.RecordDecline(booking.StartPayment(_checkoutAt), "card_declined", _later);

        booking.Cancel();

        booking.Status.ShouldBe(BookingStatus.Cancelled);
    }

    [Fact]
    public void Cancelling_while_a_payment_is_open_throws()
    {
        var booking = PendingBooking();
        booking.StartPayment(_checkoutAt);

        Should.Throw<InvalidOperationException>(booking.Cancel);
    }

    [Fact]
    public void Confirmed_booking_accepts_no_further_changes()
    {
        var booking = PendingBooking();
        var payment = booking.StartPayment(_checkoutAt);
        booking.Confirm(payment, "ch_1", _later);

        booking.ShouldSatisfyAllConditions(
            () => Should.Throw<InvalidOperationException>(() => booking.StartPayment(_later)),
            () => Should.Throw<InvalidOperationException>(() => booking.Confirm(payment, "ch_1", _later)),
            () => Should.Throw<InvalidOperationException>(() => booking.Refund(payment, "ch_1", _later)),
            () => Should.Throw<InvalidOperationException>(booking.Cancel));
    }

    [Fact]
    public void Resolved_payment_cannot_be_resolved_again()
    {
        var booking = PendingBooking();
        var payment = booking.StartPayment(_checkoutAt);
        booking.RecordDecline(payment, "card_declined", _later);

        booking.ShouldSatisfyAllConditions(
            () => Should.Throw<InvalidOperationException>(() => booking.Confirm(payment, "ch_1", _later)),
            () => Should.Throw<InvalidOperationException>(() => booking.RecordDecline(payment, "card_declined", _later)),
            () => Should.Throw<InvalidOperationException>(() => booking.RecordUnknownOutcome(payment, _later)));
        booking.Status.ShouldBe(BookingStatus.PendingPayment);
    }

    [Fact]
    public void Payment_of_another_booking_is_rejected()
    {
        var booking = PendingBooking();
        var foreign = PendingBooking().StartPayment(_checkoutAt);

        Should.Throw<ArgumentException>(() => booking.Confirm(foreign, "ch_1", _later));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Outcome_without_a_gateway_reference_is_rejected(string blank)
    {
        var booking = PendingBooking();
        var payment = booking.StartPayment(_checkoutAt);

        booking.ShouldSatisfyAllConditions(
            () => Should.Throw<ArgumentException>(() => booking.Confirm(payment, blank, _later)),
            () => Should.Throw<ArgumentException>(() => booking.RecordDecline(payment, blank, _later)));
        payment.Status.ShouldBe(PaymentStatus.Pending);
    }

    private static Booking PendingBooking() => Booking.Create(Confirming(checkoutAt: _checkoutAt).Hold, _checkoutAt);
}
