using System.ComponentModel.DataAnnotations;

namespace Ticketing.Api.RateLimiting;

/// <summary>
/// The <c>RateLimits</c> settings permits per caller in each fixed one-minute
/// window. A bad value fails at startup.
/// </summary>
internal sealed class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    /// <summary>Hold requests per user per minute.</summary>
    [Range(1, 10_000)]
    public int HoldsPerUser { get; set; } = 10;

    /// <summary>Login attempts per client IP address per minute, successful or not.</summary>
    [Range(1, 10_000)]
    public int LoginsPerIp { get; set; } = 5;

}
