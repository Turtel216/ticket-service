using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Auth;

/// <summary>Self-issued HS256 access tokens.</summary>
internal sealed class JwtTokenIssuer(IOptions<JwtOptions> options, TimeProvider time) : ITokenIssuer
{
    private readonly JsonWebTokenHandler _handler = new();

    public IssuedToken Issue(User user)
    {
        var jwt = options.Value;
        // Token times are whole seconds; truncating first makes expiresAt equal the exp claim.
        var now = WholeSeconds(time.GetUtcNow());
        var expiresAt = now + jwt.Lifetime;

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = jwt.SigningCredentials,
            Claims = new Dictionary<string, object>
            {
                [JwtClaims.Subject] = user.Id.ToString(),
                [JwtClaims.Email] = user.Email.Value,
                [JwtClaims.Role] = user.Role.ToString(),
                [JwtClaims.TokenId] = Guid.CreateVersion7(now).ToString(),
            },
        });

        return new IssuedToken(token, expiresAt);
    }

    private static DateTimeOffset WholeSeconds(DateTimeOffset instant) =>
        instant.AddTicks(-(instant.Ticks % TimeSpan.TicksPerSecond));
}
