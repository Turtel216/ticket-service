using Ticketing.Application.Abstractions;
using Ticketing.Domain.Common;
using Ticketing.Domain.Events;

namespace Ticketing.Application.Events.CreateEvent;

/// <summary>
/// <c>POST /events</c>: an Admin creates an event with all its seats. The event
/// goes on sale at once, as there is no separate publish step, and event and seats are saved together.
/// </summary>
public sealed class CreateEventHandler(IAppDbContext db, TimeProvider time)
{
    public async Task<Result<EventDetails>> Handle(CreateEventCommand command, CancellationToken cancellationToken)
    {
        var created = Plan(command, time.GetUtcNow());
        if (created is Result<NewEvent>.Success(var (@event, seats)))
        {
            db.Events.Add(@event);
            db.Seats.AddRange(seats);
            await db.SaveChangesAsync(cancellationToken);
        }

        return created.Map(static created => new EventDetails(
            created.Event.Id, created.Event.Name, created.Event.Venue, created.Event.StartsAt, created.Event.Status,
            AvailableSeats: created.Seats.Count));
    }

    /// <summary>The event, published, and its seats; nothing is saved yet.</summary>
    private static Result<NewEvent> Plan(CreateEventCommand command, DateTimeOffset now) =>
        Event.Create(command.Name, command.Venue, command.StartsAt, now).Bind(@event =>
            SeatSpecs.FromLayout(command.Sections).Bind(layout =>
                @event.CreateSeats(layout, now).Bind(seats =>
                    @event.Publish(now).Map(_ => new NewEvent(@event, seats)))));

    private sealed record NewEvent(Event Event, IReadOnlyList<Seat> Seats);
}
