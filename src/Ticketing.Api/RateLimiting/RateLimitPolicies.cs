namespace Ticketing.Api.RateLimiting;

/// <summary>Rate-limiting policies that endpoints require.</summary>
internal static class RateLimitPolicies
{
    /// <summary><c>POST /events/{eventId}/holds</c>, partitioned by the caller's user ID.</summary>
    public const string HoldsPerUser = "holds-per-user";
}
