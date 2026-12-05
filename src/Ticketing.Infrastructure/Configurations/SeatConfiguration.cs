using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;

namespace Ticketing.Infrastructure.Persistence.Configurations;

internal sealed class SeatConfiguration : IEntityTypeConfiguration<Seat>
{
    private static readonly string _isHeld = Sql.Is("status", SeatStatus.Held);
    private static readonly string _isSold = Sql.Is("status", SeatStatus.Sold);

    public void Configure(EntityTypeBuilder<Seat> builder)
    {
        builder.ToTable("seats", static table =>
        {
            table.HasCheckConstraint("ck_seats_status", Sql.IsDefined<SeatStatus>("status"));
            table.HasCheckConstraint("ck_seats_number_positive", "number >= 1");
            table.HasMoneyChecks("price_minor");

            // Seat's invariants: Held ⇔ hold_id and held_until are set; Sold ⇔ booking_id is set.
            table.HasCheckConstraint("ck_seats_held",
                $"{Sql.Iff(_isHeld, "hold_id IS NOT NULL")} AND {Sql.Iff(_isHeld, "held_until IS NOT NULL")}");
            table.HasCheckConstraint("ck_seats_sold", Sql.Iff(_isSold, "booking_id IS NOT NULL"));
        });

        builder.HasKey(static s => s.Id);
        builder.Property(static s => s.Id).ValueGeneratedNever();

        // Get only properties are not mapped by convention.
        builder.Property(static s => s.EventId);

        // The hidden xmin system column: no real column, no migration.
        builder.Property(static s => s.Version).IsRowVersion();

        builder.ComplexProperty(static s => s.Label, static label =>
        {
            label.Property(static l => l.Section).HasColumnName("section");
            label.Property(static l => l.Row).HasColumnName("row");
            label.Property(static l => l.Number).HasColumnName("number");
        });
        builder.ComplexProperty(static s => s.Price, static price => price.MapMoney("price_minor"));

        builder.HasOne<Event>().WithMany().HasForeignKey(static s => s.EventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Hold>().WithMany().HasForeignKey(static s => s.HoldId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Booking>().WithMany().HasForeignKey(static s => s.BookingId).OnDelete(DeleteBehavior.Restrict);

        // ux_seats_event_label (event_id, section, row, number) is created by hand in the
        // InitialSchema migration: EF Core 10 cannot index complex-type properties.

        // Seat map and availability counts.
        builder.HasIndex(static s => new { s.EventId, s.Status });

        // The sweeper finds lapsed seats without scanning free or sold ones.
        builder.HasIndex(static s => s.HeldUntil)
            .HasDatabaseName("ix_seats_held_until_held")
            .HasFilter(_isHeld);
    }
}
