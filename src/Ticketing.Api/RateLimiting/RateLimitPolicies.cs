namespace Ticketing.Api.RateLimiting;

/// <summary>Rate-limiting policies that endpoints require.</summary>
internal static class RateLimitPolicies
{
    /// <summary><c>POST /events/{eventId}/holds</c>, partitioned by the caller's user ID.</summary>
    public const string HoldsPerUser = "holds-per-user";

    /// <summary>
    /// <c>POST /auth/login</c>, partitioned by the client's IP address, to slow down password guessing. Behind a
    /// reverse proxy every client shares the proxy's address until forwarded headers are configured.
    /// </summary>
    public const string LoginsPerIp = "logins-per-ip";
}
