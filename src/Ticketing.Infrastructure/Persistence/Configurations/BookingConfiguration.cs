using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Persistence.Configurations;

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings", static table =>
        {
            table.HasCheckConstraint("ck_bookings_status", Sql.IsDefined<BookingStatus>("status"));
            table.HasMoneyChecks("total_minor");
            table.HasCheckConstraint("ck_bookings_confirmed_at",
                Sql.Iff(Sql.Is("status", BookingStatus.Confirmed), "confirmed_at IS NOT NULL"));
        });

        builder.HasKey(static b => b.Id);
        builder.Property(static b => b.Id).ValueGeneratedNever();

        // Get-only properties are not mapped by convention.
        builder.Property(static b => b.HoldId);
        builder.Property(static b => b.UserId);
        builder.Property(static b => b.EventId);
        builder.Property(static b => b.CreatedAt);
        builder.Property(static b => b.Version).IsRowVersion();

        builder.ComplexProperty(static b => b.Total, static total => total.MapMoney("total_minor"));

        // One booking per hold.
        builder.HasOne<Hold>().WithOne().HasForeignKey<Booking>(static b => b.HoldId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(static b => b.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(static b => b.EventId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(static b => b.HoldId).HasDatabaseName("ux_bookings_hold_id").IsUnique();

        builder.HasMany(static b => b.Payments)
            .WithOne()
            .HasForeignKey(static p => p.BookingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(static b => b.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(static b => b.OpenPayment);

        // A user's bookings, newest first (GET /bookings).
        builder.HasIndex(static b => new { b.UserId, b.CreatedAt });
    }
}
