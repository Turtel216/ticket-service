using Microsoft.AspNetCore.Http.HttpResults;
using Ticketing.Api.ErrorHandling;
using Ticketing.Application.Events;
using Ticketing.Application.Events.GetEventDetails;
using Ticketing.Application.Events.GetSeatMap;

namespace Ticketing.Api.Endpoints;

/// <summary>Events and their seats: reads are open to anyone.</summary>
internal static class EventEndpoints
{
    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder api)
    {
        var events = api.MapGroup("/events").WithTags("Events");

        events.MapGet("/{eventId:guid}", GetEventAsync).AllowAnonymous();
        events.MapGet("/{eventId:guid}/seats", GetSeatMapAsync).AllowAnonymous();

        return api;
    }

    private static async Task<Results<Ok<SeatMap>, ProblemHttpResult>> GetSeatMapAsync(
        Guid eventId, GetSeatMapHandler handler, CancellationToken cancellationToken) =>
        (await handler.Handle(new GetSeatMapQuery(eventId), cancellationToken)).ToHttpResult(TypedResults.Ok);
    private static async Task<Results<Ok<EventDetails>, ProblemHttpResult>> GetEventAsync(
            Guid eventId, GetEventDetailsHandler handler, CancellationToken cancellationToken) =>
            (await handler.Handle(new GetEventDetailsQuery(eventId), cancellationToken)).ToHttpResult(TypedResults.Ok);
}
