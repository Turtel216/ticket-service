namespace Ticketing.Infrastructure.Background;

/// <summary>What one sweep changed.</summary>
internal sealed record SweepResult(int SeatsReleased, int HoldsExpired)
{
    public bool ChangedNothing => this is { SeatsReleased: 0, HoldsExpired: 0 };
}
