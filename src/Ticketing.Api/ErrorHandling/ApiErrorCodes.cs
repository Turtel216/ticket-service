namespace Ticketing.Api.ErrorHandling;

/// <summary>
/// Error codes the HTTP pipeline raises on its own, before any handler runs
/// (authentication, rate limiting).
/// </summary>
internal static class ApiErrorCodes
{
    public const string Unauthenticated = "unauthenticated";
    public const string Forbidden = "forbidden";
    public const string RateLimited = "rate_limited";
}
