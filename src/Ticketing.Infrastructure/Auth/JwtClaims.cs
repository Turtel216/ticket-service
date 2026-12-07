using Microsoft.IdentityModel.JsonWebTokens;

namespace Ticketing.Infrastructure.Auth;

/// <summary>
/// The claims of an access token. Inbound claim mapping is off,
/// so the API reads them under these short JWT names.
/// </summary>
public static class JwtClaims
{
    public const string Subject = JwtRegisteredClaimNames.Sub;
    public const string Email = JwtRegisteredClaimNames.Email;
    public const string Role = "role";
    public const string TokenId = JwtRegisteredClaimNames.Jti;
}
