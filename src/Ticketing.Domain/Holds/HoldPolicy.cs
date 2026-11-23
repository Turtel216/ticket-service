namespace Ticketing.Domain.Holds;

/// <summary>
/// The tunable limits of a hold, bound from the <c>Holds</c> settings.
/// </summary>
public sealed record HoldPolicy
{
    public HoldPolicy(TimeSpan duration, TimeSpan paymentWindow, int maxSeats)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(paymentWindow, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSeats, 1);

        Duration = duration;
        PaymentWindow = paymentWindow;
        MaxSeats = maxSeats;
    }

    public static HoldPolicy Default { get; } = new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(2), maxSeats: 6);

    /// <summary>How long a new hold lasts.</summary>
    public TimeSpan Duration { get; }

    /// <summary>The least time a checkout gets once it starts, even if the hold expires sooner.</summary>
    public TimeSpan PaymentWindow { get; }

    public int MaxSeats { get; }
}
