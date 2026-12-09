using Microsoft.AspNetCore.Http.HttpResults;
using Ticketing.Api.Auth;
using Ticketing.Api.ErrorHandling;
using Ticketing.Application.Events;
using Ticketing.Application.Events.CreateEvent;
using Ticketing.Application.Events.GetEventDetails;
using Ticketing.Application.Events.GetSeatMap;
using Ticketing.Application.Events.ListEvents;

namespace Ticketing.Api.Endpoints;

/// <summary>Events and their seats: reads are open to anyone.</summary>
internal static class EventEndpoints
{
    /// <summary>
    /// The route a created events location points at.
    /// </summary>
    private const string GetEventRoute = "GetEvent";
    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder api)
    {
        var events = api.MapGroup("/events").WithTags("Events");

        events.MapGet("", ListEventsAsync).AllowAnonymous();
        events.MapPost("", CreateEventAsync).RequireAuthorization(AuthPolicies.Admin);
        events.MapGet("/{eventId:guid}", GetEventAsync).AllowAnonymous().WithName(GetEventRoute);
        events.MapGet("/{eventId:guid}/seats", GetSeatMapAsync).AllowAnonymous();

        return api;
    }

    private static async Task<Results<Ok<EventPage>, ProblemHttpResult>> ListEventsAsync(
            [AsParameters] ListEventsQuery query, ListEventsHandler handler, CancellationToken cancellationToken) =>
        (await handler.Handle(query, cancellationToken)).ToHttpResult(TypedResults.Ok);
    private static async Task<Results<Ok<SeatMap>, ProblemHttpResult>> GetSeatMapAsync(
        Guid eventId, GetSeatMapHandler handler, CancellationToken cancellationToken) =>
        (await handler.Handle(new GetSeatMapQuery(eventId), cancellationToken)).ToHttpResult(TypedResults.Ok);
    private static async Task<Results<Ok<EventDetails>, ProblemHttpResult>> GetEventAsync(
            Guid eventId, GetEventDetailsHandler handler, CancellationToken cancellationToken) =>
            (await handler.Handle(new GetEventDetailsQuery(eventId), cancellationToken)).ToHttpResult(TypedResults.Ok);

    // 201 with the event as GET /events/{eventId} shows it, and a Location pointing there.
    private static async Task<Results<CreatedAtRoute<EventDetails>, ProblemHttpResult>> CreateEventAsync(
        CreateEventCommand command, CreateEventHandler handler, CancellationToken cancellationToken) =>
        (await handler.Handle(command, cancellationToken)).ToHttpResult(static details =>
            TypedResults.CreatedAtRoute(details, GetEventRoute, new { eventId = details.Id }));
}
