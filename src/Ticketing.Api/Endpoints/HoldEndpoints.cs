using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Ticketing.Api.Auth;
using Ticketing.Api.ErrorHandling;
using Ticketing.Api.RateLimiting;
using Ticketing.Application.Holds;
using Ticketing.Application.Holds.CreateHold;
using Ticketing.Application.Holds.GetHold;
using Ticketing.Application.Holds.ReleaseHold;

namespace Ticketing.Api.Endpoints;

/// <summary>Holds: a Customer reserves seats for a limited time.</summary>
internal static class HoldEndpoints
{
    /// <summary>The route a created holds Location points at.</summary>
    private const string GetHoldRoute = "GetHold";

    public static IEndpointRouteBuilder MapHoldEndpoints(this IEndpointRouteBuilder api)
    {
        // An Admin is not a Customer and cannot hold seats.
        api.MapPost("/events/{eventId:guid}/holds", CreateHoldAsync)
            .WithTags("Holds")
            .RequireAuthorization(AuthPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.HoldsPerUser);

        var holds = api.MapGroup("/holds").WithTags("Holds").RequireAuthorization(AuthPolicies.Customer);
        holds.MapGet("/{holdId:guid}", GetHoldAsync).WithName(GetHoldRoute);
        holds.MapDelete("/{holdId:guid}", ReleaseHoldAsync);

        return api;
    }


    private static async Task<Results<CreatedAtRoute<HoldDetails>, ProblemHttpResult>> CreateHoldAsync(
            Guid eventId, CreateHoldRequest request, CreateHoldHandler handler, CancellationToken cancellationToken) =>
            (await handler.Handle(new CreateHoldCommand(eventId, request.SeatIds), cancellationToken))
                .ToHttpResult(static hold => TypedResults.CreatedAtRoute(hold, GetHoldRoute, new { holdId = hold.HoldId }));


    private static async Task<Results<Ok<HoldDetails>, ProblemHttpResult>> GetHoldAsync(
    Guid holdId, GetHoldHandler handler, CancellationToken cancellationToken) =>
    (await handler.Handle(new GetHoldQuery(holdId), cancellationToken)).ToHttpResult(TypedResults.Ok);

    // 204 whether this call released the hold or an earlier one did.
    private static async Task<Results<NoContent, ProblemHttpResult>> ReleaseHoldAsync(
        Guid holdId, ReleaseHoldHandler handler, CancellationToken cancellationToken) =>
        (await handler.Handle(new ReleaseHoldCommand(holdId), cancellationToken))
            .ToHttpResult(static _ => TypedResults.NoContent());


}

/// <summary>The body of <c>POST /events/{eventId}/holds</c>: <c>{ "seatIds": [...] }</c>.</summary>
public sealed record CreateHoldRequest([Required] IReadOnlyList<Guid> SeatIds);
