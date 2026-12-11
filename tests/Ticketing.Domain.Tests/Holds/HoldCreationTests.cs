using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using static Ticketing.Domain.Tests.Holds.HoldScenarios;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Holds;

/// <summary>The (new) → Active row of the hold state table, and its guards.</summary>
public sealed class HoldCreationTests
{
    private static readonly Guid _otherUserId = Guid.CreateVersion7(Now);

    [Fact]
    public void Hold_on_available_seats_is_active_until_the_hold_duration_passes()
    {
        var (@event, _, hold) = Active();

        hold.ShouldSatisfyAllConditions(
            () => hold.Status.ShouldBe(HoldStatus.Active),
            () => hold.UserId.ShouldBe(UserId),
            () => hold.EventId.ShouldBe(@event.Id),
            () => hold.CreatedAt.ShouldBe(Now),
            () => hold.ExpiresAt.ShouldBe(Now.AddMinutes(10)),
            () => hold.PaymentDeadline.ShouldBeNull(),
            () => hold.Id.Version.ShouldBe(7));
    }

    [Fact]
    public void Hold_claims_every_seat_until_it_expires()
    {
        var (_, seats, hold) = Active(seatCount: 3);

        seats.ShouldAllBe(seat =>
            seat.Status == SeatStatus.Held && seat.HoldId == hold.Id && seat.HeldUntil == hold.ExpiresAt);
    }

    [Fact]
    public void Hold_snapshots_seat_prices_in_seat_id_order_and_totals_them()
    {
        var @event = OnSaleEvent();
        Seat[] seats = [NewSeat(@event.Id, 1, price: 4500), NewSeat(@event.Id, 2, price: 3000)];

        var hold = Hold.Create(UserId, @event, [.. seats.Reverse()], Policy, Now).ShouldBeSuccess();

        hold.Items.ShouldBe([.. seats.OrderBy(static s => s.Id).Select(static s => new HoldItem(s.Id, s.Price))]);
        hold.Total.ShouldBe(Eur(7500));
    }

    [Fact]
    public void Hold_may_take_the_maximum_number_of_seats() =>
        Active(seatCount: Policy.MaxSeats).Hold.Items.Count.ShouldBe(6);

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void Hold_with_no_seats_or_more_than_the_maximum_is_rejected(int seatCount)
    {
        var @event = OnSaleEvent();

        Hold.Create(UserId, @event, NewSeats(@event.Id, seatCount), Policy, Now)
            .ShouldBeFailure(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Hold_listing_a_seat_twice_is_rejected()
    {
        var @event = OnSaleEvent();
        var seat = NewSeat(@event.Id);

        Hold.Create(UserId, @event, [seat, seat], Policy, Now).ShouldBeFailure(ErrorCodes.ValidationFailed);
        seat.Status.ShouldBe(SeatStatus.Available);
    }

    [Fact]
    public void Seat_selection_comes_back_in_ascending_id_order()
    {
        Guid[] seatIds = [.. Enumerable.Range(0, 3).Select(static _ => Guid.CreateVersion7(Now))];

        Hold.SelectSeats([.. seatIds.Reverse()], Policy).ShouldBeSuccess().ShouldBe(seatIds.Order());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void Seat_selection_of_no_seats_or_more_than_the_maximum_is_rejected(int seatCount) =>
        Hold.SelectSeats([.. Enumerable.Range(0, seatCount).Select(static _ => Guid.CreateVersion7(Now))], Policy)
            .ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Fact]
    public void Seat_selection_listing_a_seat_twice_is_rejected()
    {
        var seatId = Guid.CreateVersion7(Now);

        Hold.SelectSeats([seatId, seatId], Policy).ShouldBeFailure(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Hold_on_a_seat_of_another_event_is_rejected()
    {
        var @event = OnSaleEvent();

        Hold.Create(UserId, @event, [NewSeat(@event.Id, 1), NewSeat(OnSaleEvent().Id, 2)], Policy, Now)
            .ShouldBeFailure(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Hold_on_a_draft_event_is_rejected()
    {
        var @event = DraftEvent();

        Hold.Create(UserId, @event, NewSeats(@event.Id, 1), Policy, Now).ShouldBeFailure(ErrorCodes.EventNotOnSale);
    }

    [Fact]
    public void Hold_on_an_event_that_has_started_is_rejected()
    {
        var @event = OnSaleEvent(startsAt: Now.AddHours(1));

        Hold.Create(UserId, @event, NewSeats(@event.Id, 1), Policy, Now.AddHours(1))
            .ShouldBeFailure(ErrorCodes.EventNotOnSale);
    }

    [Fact]
    public void Hold_on_seats_priced_in_two_currencies_is_rejected()
    {
        var @event = OnSaleEvent();
        var label = SeatLabel.Create("B", "1", 1).ShouldBeSuccess();
        var dollarSeat = Seat.Create(@event.Id, label, Money.Create(4500, "USD").ShouldBeSuccess(), Now);

        Hold.Create(UserId, @event, [NewSeat(@event.Id), dollarSeat], Policy, Now)
            .ShouldBeFailure(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Hold_on_a_seat_someone_else_holds_lists_that_seat_and_changes_nothing()
    {
        var @event = OnSaleEvent();
        var seats = NewSeats(@event.Id, 3);
        var taken = seats[1];
        Hold.Create(_otherUserId, @event, [taken], Policy, Now).ShouldBeSuccess();

        var error = Hold.Create(UserId, @event, seats, Policy, Now.AddMinutes(1))
            .ShouldBeFailure(ErrorCodes.SeatsUnavailable);

        error.ShouldBeOfType<SeatsUnavailableError>().SeatIds.ShouldBe([taken.Id]);
        new[] { seats[0], seats[2] }.ShouldAllBe(static seat => seat.Status == SeatStatus.Available);
    }

    [Fact]
    public void Hold_on_a_sold_seat_is_rejected()
    {
        var (@event, seats, _) = InState(HoldStatus.Confirmed);

        Hold.Create(_otherUserId, @event, seats, Policy, Now.AddMinutes(2))
            .ShouldBeFailure(ErrorCodes.SeatsUnavailable)
            .ShouldBeOfType<SeatsUnavailableError>().SeatIds.ShouldBe([.. seats.Select(static s => s.Id).Order()]);
    }

    [Fact]
    public void Seat_of_a_lapsed_hold_can_be_held_by_someone_else_before_any_sweep()
    {
        var (@event, seats, firstHold) = Active();

        var secondHold = Hold.Create(_otherUserId, @event, seats, Policy, ExpiresAt).ShouldBeSuccess();

        seats.ShouldAllBe(seat => seat.HoldId == secondHold.Id);
        (firstHold.Status, firstHold.StatusAt(ExpiresAt)).ShouldBe((HoldStatus.Active, HoldStatus.Expired));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    public void Active_hold_reads_as_expired_from_ExpiresAt(int secondsFromExpiry, bool expired) =>
        Active().Hold.StatusAt(ExpiresAt.AddSeconds(secondsFromExpiry))
            .ShouldBe(expired ? HoldStatus.Expired : HoldStatus.Active);

    [Fact]
    public void Policy_defaults_match_the_settings_table() =>
        (Policy.Duration, Policy.PaymentWindow, Policy.MaxSeats)
            .ShouldBe((TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(2), 6));

    [Theory]
    [InlineData(0, 120, 6)]
    [InlineData(600, 0, 6)]
    [InlineData(600, 120, 0)]
    public void Policy_without_positive_limits_is_rejected(int durationSeconds, int windowSeconds, int maxSeats) =>
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new HoldPolicy(TimeSpan.FromSeconds(durationSeconds), TimeSpan.FromSeconds(windowSeconds), maxSeats));
}
