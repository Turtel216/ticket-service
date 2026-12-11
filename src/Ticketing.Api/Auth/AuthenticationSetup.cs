using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Auth;

namespace Ticketing.Api.Auth;

internal static class AuthenticationSetup
{
    /// <summary>
    /// Bearer tokens checked with the same <see cref="JwtOptions"/> the issuer signs with, and the
    /// role-based policies, plus the  <see cref="ICurrentUser"/> handlers read the caller from.
    /// </summary>
    public static IServiceCollection AddTicketingAuth(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, TimeProvider>(static (bearer, jwt, time) =>
            {
                // Keep sub, email and role under their JWT names instead of the long WS-* claim URIs.
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = jwt.Value.ToValidationParameters(time);
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.Admin, static policy => policy.RequireRole(nameof(UserRole.Admin)))
            .AddPolicy(AuthPolicies.Customer, static policy => policy.RequireRole(nameof(UserRole.Customer)));

        // Handlerslearn who is calling from the validated token, not from the request body
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        return services;
    }
}
