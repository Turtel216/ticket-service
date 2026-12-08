using Ticketing.Domain.Common;

namespace Ticketing.Domain.Events;

/// <summary>One seat of a layout, before it exists: where it is and what it costs.</summary>
public sealed record SeatSpec(SeatLabel Label, Money Price);


