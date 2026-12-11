using Ticketing.Application.Abstractions;
using Ticketing.Infrastructure.Auth;

namespace Ticketing.Api.Auth;

/// <summary>The caller as the bearer token names them: the <c>sub</c> claim, which holds the user's ID.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    public Guid Id =>
        http.HttpContext?.User.FindFirst(JwtClaims.Subject)?.Value is { } subject && Guid.TryParse(subject, out var id)
            ? id
            : throw new InvalidOperationException(
                "The request has no authenticated user; its endpoint must require an authorization policy.");
}
