using Microsoft.AspNetCore.Http.HttpResults;
using Ticketing.Api.ErrorHandling;
using Ticketing.Application.Auth.Register;

namespace Ticketing.Api.Endpoints;

/// <summary>Sign-up and sign-in, open to anonymous callers.</summary>
internal static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth").AllowAnonymous();

        auth.MapPost("/register", RegisterAsync);

        return api;
    }

    // No Location means there is no endpoint that reads an account back.
    private static async Task<Results<Created<RegisteredUser>, ProblemHttpResult>> RegisterAsync(
        RegisterCommand command, RegisterHandler handler, CancellationToken cancellationToken) =>
        (await handler.Handle(command, cancellationToken)).ToHttpResult(static user => TypedResults.Created((string?)null, user));
}
