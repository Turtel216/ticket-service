using Ticketing.Domain.Common;

namespace Ticketing.Domain.Holds;

/// <summary>A seat of a hold, with its price snapshotted when the hold was placed.</summary>
public sealed record class HoldItem(Guid SeatId, Money Price)
{
    /// <summary>For EF Core, which cannot pass complex properties to a constructor and sets every property itself.</summary>
    private HoldItem() : this(Guid.Empty, null!) { }
}
