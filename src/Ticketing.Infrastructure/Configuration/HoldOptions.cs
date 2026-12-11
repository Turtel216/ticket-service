using System.ComponentModel.DataAnnotations;
using Ticketing.Domain.Holds;

namespace Ticketing.Infrastructure.Configuration;

/// <summary>
/// The <c>Holds</c> settings, checked at startup and handed to the domain as a
/// <see cref="HoldPolicy"/>. Unset values keep the policy's defaults.
/// </summary>
public sealed class HoldOptions
{
    public const string SectionName = "Holds";

    /// <summary>How long a new hold lasts.</summary>
    [TimeSpanRange("00:01:00", "01:00:00")]
    public TimeSpan Duration { get; set; } = HoldPolicy.Default.Duration;

    /// <summary>The least time a checkout gets once it starts.</summary>
    [TimeSpanRange("00:00:10", "00:30:00")]
    public TimeSpan PaymentWindow { get; set; } = HoldPolicy.Default.PaymentWindow;

    /// <summary>Seats per hold.</summary>
    [Range(1, 100)]
    public int MaxSeats { get; set; } = HoldPolicy.Default.MaxSeats;

    public HoldPolicy ToPolicy() => new(Duration, PaymentWindow, MaxSeats);
}
