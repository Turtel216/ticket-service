using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;

namespace Ticketing.Infrastructure.Persistence.Configurations;

/// <summary>
/// A plain entity rather than an owned type, because owned types cannot contain the
/// <see cref="Domain.Common.Money"/> complex property. It is still part of the hold: it has no
/// <c>DbSet</c>, its key includes the hold's ID, and it is auto-included and cascade-deleted with it.
/// </summary>
internal sealed class HoldItemConfiguration : IEntityTypeConfiguration<HoldItem>
{
    /// <summary>A shadow property: the domain record knows its seat, not its hold.</summary>
    public const string HoldIdProperty = "HoldId";

    public void Configure(EntityTypeBuilder<HoldItem> builder)
    {
        builder.ToTable("hold_items", static table => table.HasMoneyChecks("price_minor"));

        builder.Property<Guid>(HoldIdProperty);
        builder.HasKey(HoldIdProperty, nameof(HoldItem.SeatId));
        builder.Property(static i => i.SeatId);

        builder.HasOne<Seat>().WithMany().HasForeignKey(static i => i.SeatId).OnDelete(DeleteBehavior.Restrict);

        builder.ComplexProperty(static i => i.Price, static price => price.MapMoney("price_minor"));
    }
}
