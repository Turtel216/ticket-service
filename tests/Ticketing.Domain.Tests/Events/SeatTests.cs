using Ticketing.Domain.Events;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Events;

public sealed class SeatTests
{
    private static readonly Guid _eventId = Guid.CreateVersion7(Now);
    private static readonly Guid _holdId = Guid.CreateVersion7(Now);
    private static readonly Guid _otherHoldId = Guid.CreateVersion7(Now);
    private static readonly Guid _bookingId = Guid.CreateVersion7(Now);

    [Fact]
    public void New_seat_is_available_and_unclaimed()
    {
        var seat = NewSeat(_eventId, number: 3, price: 4500);

        seat.ShouldSatisfyAllConditions(
            () => seat.EventId.ShouldBe(_eventId),
            () => seat.Label.ToString().ShouldBe("A-1-3"),
            () => seat.Price.ShouldBe(Eur(4500)),
            () => seat.Status.ShouldBe(SeatStatus.Available),
            () => seat.HoldId.ShouldBeNull(),
            () => seat.HeldUntil.ShouldBeNull(),
            () => seat.BookingId.ShouldBeNull(),
            () => seat.Id.Version.ShouldBe(7));
    }

    // The availability rule: Available, or Held with HeldUntil <= now.

    [Fact]
    public void Available_seat_is_available() =>
        NewSeat(_eventId).IsAvailableAt(Now).ShouldBeTrue();

    [Theory]
    [InlineData(60, false)]
    [InlineData(0, true)]
    [InlineData(-60, true)]
    public void Held_seat_is_available_once_HeldUntil_is_reached(int secondsUntilHeldUntil, bool expected)
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));
        var at = Now.AddMinutes(10).AddSeconds(-secondsUntilHeldUntil);

        seat.IsAvailableAt(at).ShouldBe(expected);
    }

    [Fact]
    public void Lapsed_hold_reads_as_available_while_the_stored_status_stays_held()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));

        (seat.Status, seat.StatusAt(Now.AddMinutes(10))).ShouldBe((SeatStatus.Held, SeatStatus.Available));
    }

    [Fact]
    public void Held_seat_reads_as_held_before_HeldUntil() =>
        HeldSeat(heldUntil: Now.AddMinutes(10)).StatusAt(Now.AddMinutes(9)).ShouldBe(SeatStatus.Held);

    [Fact]
    public void Sold_seat_is_never_available()
    {
        var seat = SoldSeat();

        (seat.StatusAt(Now.AddYears(1)), seat.IsAvailableAt(Now.AddYears(1))).ShouldBe((SeatStatus.Sold, false));
    }

    [Fact]
    public void Query_form_of_the_availability_rule_agrees_with_IsAvailableAt()
    {
        Seat[] seats = [NewSeat(_eventId), HeldSeat(heldUntil: Now.AddMinutes(10)), SoldSeat()];
        DateTimeOffset[] times = [Now, Now.AddMinutes(10).AddTicks(-1), Now.AddMinutes(10), Now.AddMinutes(11)];

        var disagreements =
            from seat in seats
            from at in times
            let query = Seat.AvailableAt(at).Compile()(seat)
            where query != seat.IsAvailableAt(at)
            select $"{seat.Status} seat at {at:O}: query says {query}";

        disagreements.ShouldBeEmpty();
    }

    // State changes driven by Hold.

    [Fact]
    public void Placing_a_hold_claims_the_seat_until_the_given_time()
    {
        var seat = NewSeat(_eventId);

        seat.PlaceHold(_holdId, Now.AddMinutes(10), Now);

        (seat.Status, seat.HoldId, seat.HeldUntil).ShouldBe((SeatStatus.Held, _holdId, Now.AddMinutes(10)));
    }

    [Fact]
    public void Placing_a_hold_on_a_lapsed_hold_takes_the_seat_over()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));

        seat.PlaceHold(_otherHoldId, Now.AddMinutes(25), Now.AddMinutes(15));

        (seat.HoldId, seat.HeldUntil).ShouldBe((_otherHoldId, Now.AddMinutes(25)));
    }

    [Fact]
    public void Placing_a_hold_on_a_seat_held_by_someone_else_throws() =>
        Should.Throw<InvalidOperationException>(() =>
            HeldSeat(heldUntil: Now.AddMinutes(10)).PlaceHold(_otherHoldId, Now.AddMinutes(20), Now.AddMinutes(5)));

    [Fact]
    public void Placing_a_hold_on_a_sold_seat_throws() =>
        Should.Throw<InvalidOperationException>(() => SoldSeat().PlaceHold(_otherHoldId, Now.AddMinutes(10), Now));

    [Fact]
    public void Placing_a_hold_that_ends_in_the_past_throws() =>
        Should.Throw<ArgumentOutOfRangeException>(() => NewSeat(_eventId).PlaceHold(_holdId, Now, Now));

    [Fact]
    public void Extending_moves_HeldUntil()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));

        seat.ExtendHold(_holdId, Now.AddMinutes(12));

        (seat.Status, seat.HeldUntil).ShouldBe((SeatStatus.Held, Now.AddMinutes(12)));
    }

    [Fact]
    public void Extending_another_holds_seat_throws() =>
        Should.Throw<InvalidOperationException>(() =>
            HeldSeat(heldUntil: Now.AddMinutes(10)).ExtendHold(_otherHoldId, Now.AddMinutes(12)));

    [Fact]
    public void Releasing_frees_the_seat()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));

        seat.ReleaseFrom(_holdId);

        (seat.Status, seat.HoldId, seat.HeldUntil).ShouldBe((SeatStatus.Available, (Guid?)null, (DateTimeOffset?)null));
    }

    [Fact]
    public void Releasing_leaves_a_seat_another_hold_has_taken_over()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));
        seat.PlaceHold(_otherHoldId, Now.AddMinutes(25), Now.AddMinutes(15));

        seat.ReleaseFrom(_holdId);

        (seat.Status, seat.HoldId).ShouldBe((SeatStatus.Held, _otherHoldId));
    }

    [Fact]
    public void Selling_turns_the_hold_into_a_booking()
    {
        var seat = SoldSeat();

        (seat.Status, seat.BookingId, seat.HoldId, seat.HeldUntil)
            .ShouldBe((SeatStatus.Sold, _bookingId, (Guid?)null, (DateTimeOffset?)null));
    }

    [Fact]
    public void Selling_a_seat_this_hold_no_longer_carries_throws()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));
        seat.PlaceHold(_otherHoldId, Now.AddMinutes(25), Now.AddMinutes(15));

        Should.Throw<InvalidOperationException>(() => seat.Sell(_holdId, _bookingId));
    }

    private static Seat HeldSeat(DateTimeOffset heldUntil)
    {
        var seat = NewSeat(_eventId);
        seat.PlaceHold(_holdId, heldUntil, Now);
        return seat;
    }

    private static Seat SoldSeat()
    {
        var seat = HeldSeat(heldUntil: Now.AddMinutes(10));
        seat.Sell(_holdId, _bookingId);
        return seat;
    }
}
