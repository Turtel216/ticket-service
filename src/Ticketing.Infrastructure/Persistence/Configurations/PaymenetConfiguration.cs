using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Bookings;

namespace Ticketing.Infrastructure.Persistence.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    /// <summary>The second guard against a double charge.</summary>
    public const string OpenPaymentPerBookingIndex = "ux_payments_booking_open";

    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", static table =>
        {
            table.HasCheckConstraint("ck_payments_status", Sql.IsDefined<PaymentStatus>("status"));
            table.HasMoneyChecks("amount_minor");

            // Payment's invariants: only a charged attempt has a provider payment ID, only a declined one a failure code.
            table.HasCheckConstraint("ck_payments_provider_payment_id",
                Sql.Iff(Sql.In("status", PaymentStatus.Succeeded, PaymentStatus.Refunded), "provider_payment_id IS NOT NULL"));
            table.HasCheckConstraint("ck_payments_failure_code",
                Sql.Iff(Sql.Is("status", PaymentStatus.Declined), "failure_code IS NOT NULL"));
        });

        builder.HasKey(static p => p.Id);
        builder.Property(static p => p.Id).ValueGeneratedNever();

        // Get-only properties are not mapped by convention.
        builder.Property(static p => p.BookingId);
        builder.Property(static p => p.ProviderKey);
        builder.Property(static p => p.CreatedAt);
        builder.Ignore(static p => p.IsOpen);

        builder.ComplexProperty(static p => p.Amount, static amount => amount.MapMoney("amount_minor"));

        // The gateway deduplicates on this key, so it must never be reused.
        builder.HasIndex(static p => p.ProviderKey).HasDatabaseName("ux_payments_provider_key").IsUnique();

        // Every attempt of a booking, for the foreign key and for loading a booking with its payments.
        builder.HasIndex(static p => p.BookingId);

        // At most one attempt per booking whose outcome is not known yet.
        builder.HasIndex(static p => p.BookingId, OpenPaymentPerBookingIndex)
            .HasDatabaseName(OpenPaymentPerBookingIndex)
            .IsUnique()
            .HasFilter(Sql.In("status", PaymentStatus.Pending, PaymentStatus.Unknown));
    }
}
