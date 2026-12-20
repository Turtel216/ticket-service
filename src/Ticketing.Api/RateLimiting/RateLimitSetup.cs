using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Ticketing.Infrastructure.Auth;

namespace Ticketing.Api.RateLimiting;

internal static class RateLimitingSetup
{
    private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The fixed-window limits, sized by <see cref="RateLimitOptions"/>. A rejected request
    /// answers 429 with a <c>Retry-After</c> header and no body of its own: the status code pages write the
    /// problem, with code <c>rate_limited</c>.
    /// </summary>
    public static IServiceCollection AddTicketingRateLimits(this IServiceCollection services)
    {
        services.AddOptions<RateLimitOptions>()
            .BindConfiguration(RateLimitOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services.AddRateLimiter(static limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = static (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };

            limiter.AddPolicy(RateLimitPolicies.HoldsPerUser, static http => PerWindow(CallerOf(http), Limits(http).HoldsPerUser));
            limiter.AddPolicy(RateLimitPolicies.LoginsPerIp, static http => PerWindow(AddressOf(http), Limits(http).LoginsPerIp));
        });
    }

    private static RateLimitPartition<string> PerWindow(string partition, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = _window,
            QueueLimit = 0,
        });

    private static RateLimitOptions Limits(HttpContext http) =>
        http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;

    /// <summary>
    /// The user the token names. Limited endpoints require a policy, so authorization has already turned
    /// anonymous callers away, should one get through, it shares the budget of its address.
    /// </summary>
    private static string CallerOf(HttpContext http) =>
        http.User.FindFirst(JwtClaims.Subject)?.Value is { } userId ? $"user:{userId}" : AddressOf(http);

    private static string AddressOf(HttpContext http) => $"ip:{http.Connection.RemoteIpAddress}";
}
