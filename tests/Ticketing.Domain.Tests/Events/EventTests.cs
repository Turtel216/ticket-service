using Ticketing.Domain.Common;
using Ticketing.Domain.Events;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Events;

public sealed class EventTests
{
    [Fact]
    public void New_event_is_a_draft_with_trimmed_text()
    {
        var @event = Event.Create("  Concert ", " Arena  ", Now.AddDays(1), Now).ShouldBeSuccess();

        @event.ShouldSatisfyAllConditions(
            () => @event.Name.ShouldBe("Concert"),
            () => @event.Venue.ShouldBe("Arena"),
            () => @event.StartsAt.ShouldBe(Now.AddDays(1)),
            () => @event.Status.ShouldBe(EventStatus.Draft),
            () => @event.CreatedAt.ShouldBe(Now),
            () => @event.Id.Version.ShouldBe(7));
    }

    [Theory]
    [InlineData("", "Arena")]
    [InlineData("  ", "Arena")]
    [InlineData("Concert", "")]
    public void Event_without_name_or_venue_is_rejected(string name, string venue) =>
        Event.Create(name, venue, Now.AddDays(1), Now).ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void Event_that_does_not_start_in_the_future_is_rejected(int offsetSeconds) =>
        Event.Create("Concert", "Arena", Now.AddSeconds(offsetSeconds), Now).ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Fact]
    public void Publishing_a_draft_puts_it_on_sale()
    {
        var @event = DraftEvent();

        @event.Publish(Now).ShouldBeSuccess();

        @event.Status.ShouldBe(EventStatus.OnSale);
    }

    [Fact]
    public void Publishing_twice_is_rejected()
    {
        var @event = OnSaleEvent();

        @event.Publish(Now).ShouldBeFailure(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public void Publishing_after_the_start_is_rejected()
    {
        var @event = DraftEvent(startsAt: Now.AddHours(1));

        @event.Publish(Now.AddHours(1)).ShouldBeFailure(ErrorCodes.ValidationFailed);
        @event.Status.ShouldBe(EventStatus.Draft);
    }

    [Fact]
    public void Closed_event_cannot_be_published()
    {
        var @event = DraftEvent();
        @event.Close();

        @event.Publish(Now).ShouldBeFailure(ErrorCodes.ValidationFailed);
        @event.Status.ShouldBe(EventStatus.Closed);
    }

    [Fact]
    public void Draft_event_is_not_on_sale() =>
        DraftEvent().IsOnSaleAt(Now).ShouldBeFalse();

    [Fact]
    public void Published_event_is_on_sale_until_it_starts()
    {
        var startsAt = Now.AddHours(1);
        var @event = OnSaleEvent(startsAt);

        (@event.IsOnSaleAt(Now), @event.IsOnSaleAt(startsAt.AddTicks(-1)), @event.IsOnSaleAt(startsAt))
            .ShouldBe((true, true, false));
    }

    [Fact]
    public void Closed_event_is_not_on_sale()
    {
        var @event = OnSaleEvent();
        @event.Close();

        @event.IsOnSaleAt(Now).ShouldBeFalse();
    }

    [Fact]
    public void Query_form_of_the_on_sale_rule_agrees_with_IsOnSaleAt()
    {
        var startsAt = Now.AddHours(1);
        var closed = OnSaleEvent(startsAt);
        closed.Close();
        Event[] events = [DraftEvent(startsAt), OnSaleEvent(startsAt), closed];
        DateTimeOffset[] times = [Now, startsAt.AddTicks(-1), startsAt, startsAt.AddHours(1)];

        var disagreements =
            from @event in events
            from at in times
            let query = Event.OnSaleAt(at).Compile()(@event)
            where query != @event.IsOnSaleAt(at)
            select $"{@event.Status} event at {at:O}: query says {query}";

        disagreements.ShouldBeEmpty();
    }

    [Fact]
    public void Event_without_seats_is_rejected() =>
    DraftEvent().CreateSeats([], Now).ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Fact]
    public void Two_seats_at_one_position_are_rejected()
    {
        var error = DraftEvent()
            .CreateSeats([Spec("A", "1", 1, 4500), Spec("A", "1", 2, 4500), Spec("A", "1", 1, 3000)], Now)
            .ShouldBeFailure(ErrorCodes.ValidationFailed);

        error.Message.ShouldContain("A-1-1");
    }

    [Fact]
    public void Seats_priced_in_two_currencies_are_rejected() =>
        DraftEvent()
            .CreateSeats([Spec("A", "1", 1, 4500), new SeatSpec(Label("A", "1", 2), Money.Create(4500, "USD").ShouldBeSuccess())], Now)
            .ShouldBeFailure(ErrorCodes.ValidationFailed);

    private static SeatSpec Spec(string section, string row, int number, long price) =>
        new(Label(section, row, number), Eur(price));

    private static SeatLabel Label(string section, string row, int number) =>
        SeatLabel.Create(section, row, number).ShouldBeSuccess();
}
