using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Ticketing.Infrastructure.Configuration;

namespace Ticketing.Infrastructure.Auth;

/// <summary>
/// Settings shared by the token issuer and the API's bearer validation, so both agree on issuer,
/// audience, key and clock. Bound from the <c>Jwt</c> section and checked at startup.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    /// <summary>
    /// The HS256 key, from an environment variable or user-secrets, never committed. At least 32
    /// characters, and so at least 32 bytes in UTF-8.
    /// </summary>
    [Required]
    [MinLength(32)]
    public string SigningKey { get; set; } = string.Empty;

    [TimeSpanRange("00:01:00", "1.00:00:00")]
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromMinutes(60);

    [TimeSpanRange("00:00:00", "00:05:00")]
    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromSeconds(30);

    internal SigningCredentials SigningCredentials =>
        new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256);

    /// <summary>
    /// Every check required: issuer, audience, lifetime and an HS256 signature with this key. Lifetime is
    /// judged by <paramref name="time"/>, not the library's system clock, so a fake clock moves token expiry
    /// along with everything else.
    /// </summary>
    public TokenValidationParameters ToValidationParameters(TimeProvider time) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = SigningCredentials.Key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = ClockSkew,
        LifetimeValidator = (notBefore, expires, _, parameters) =>
            IsWithinLifetime(time.GetUtcNow(), notBefore, expires, parameters.ClockSkew),
        NameClaimType = JwtClaims.Subject,
        RoleClaimType = JwtClaims.Role,
    };

    internal static bool IsWithinLifetime(DateTimeOffset now, DateTime? notBefore, DateTime? expires, TimeSpan clockSkew) =>
        expires is { } expiry
        && now.UtcDateTime < expiry + clockSkew
        && (notBefore is not { } start || now.UtcDateTime >= start - clockSkew);
}
