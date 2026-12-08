using Microsoft.Extensions.Options;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Auth;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests.Auth;

/// <summary>Real access tokens, minted without a round trip through login.</summary>
internal static class Tokens
{
    /// <summary>A token the API accepts, for a user that exists only in the token.</summary>
    public static string For(UserRole role, TimeProvider time, string signingKey = ApiFactory.SigningKey) =>
        new JwtTokenIssuer(
                Options.Create(new JwtOptions { Issuer = "ticketing-api", Audience = "ticketing-api", SigningKey = signingKey }),
                time)
            .Issue(User.Register(Email.Create(AuthApi.NewEmail(role.ToString().ToLowerInvariant())).Value(), "hash", role, time.GetUtcNow()))
            .AccessToken;
}
