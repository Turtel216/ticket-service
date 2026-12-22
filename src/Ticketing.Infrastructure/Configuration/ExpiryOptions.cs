using System.ComponentModel.DataAnnotations;

namespace Ticketing.Infrastructure.Configuration;

/// <summary>
/// The Expiry settings checked at startup. They decide how soon stale rows are
/// tidied up, never whether a seat is free.
/// </summary>
public sealed class ExpiryOptions
{
    public const string SectionName = "Expiry";

    /// <summary>Time between two sweeps.</summary>
    [TimeSpanRange("00:00:01", "01:00:00")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>The most seats, and the most holds, one sweep changes. The rest wait for the next one.</summary>
    [Range(1, 10_000)]
    public int BatchSize { get; set; } = 1_000;
}
