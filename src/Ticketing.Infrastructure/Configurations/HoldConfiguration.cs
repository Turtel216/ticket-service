using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Persistence.Configurations;

internal sealed class HoldConfiguration : IEntityTypeConfiguration<Hold>
{
    /// <summary>
    /// Named because the create-hold handler recognises its unique violation as <c>open_hold_exists</c>.
    /// </summary>
    public const string OpenHoldPerUserAndEventIndex = "ux_holds_user_event_open";

    private static readonly string _isOpen = Sql.In("status", HoldStatus.Active, HoldStatus.Confirming);

    public void Configure(EntityTypeBuilder<Hold> builder)
    {
        builder.ToTable("holds", static table =>
        {
            table.HasCheckConstraint("ck_holds_status", Sql.IsDefined<HoldStatus>("status"));
            table.HasCheckConstraint("ck_holds_expires_after_creation", "expires_at > created_at");

            // Confirming always has a payment deadline; Active and Released never do. Confirmed and
            // Expired keep whatever they had when they left Confirming or Active.
            table.HasCheckConstraint("ck_holds_payment_deadline",
                $"({Sql.Is("status", HoldStatus.Confirming)} AND payment_deadline IS NOT NULL)"
                + $" OR ({Sql.In("status", HoldStatus.Active, HoldStatus.Released)} AND payment_deadline IS NULL)"
                + $" OR {Sql.In("status", HoldStatus.Confirmed, HoldStatus.Expired)}");
            table.HasCheckConstraint("ck_holds_payment_deadline_after_expiry",
                "payment_deadline IS NULL OR payment_deadline >= expires_at");
        });

        builder.HasKey(static h => h.Id);
        builder.Property(static h => h.Id).ValueGeneratedNever();

        // Get-only properties are not mapped by convention.
        builder.Property(static h => h.UserId);
        builder.Property(static h => h.EventId);
        builder.Property(static h => h.CreatedAt);
        builder.Property(static h => h.ExpiresAt);
        builder.Property(static h => h.Version).IsRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(static h => h.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(static h => h.EventId).OnDelete(DeleteBehavior.Restrict);

        // Items are part of the hold: written and deleted with it (see HoldItemConfiguration).
        builder.HasMany(static h => h.Items)
            .WithOne()
            .HasForeignKey(HoldItemConfiguration.HoldIdProperty)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(static h => h.Items).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();

        // F5 in the database: at most one open hold per user and event, even under parallel requests.
        builder.HasIndex(static h => new { h.UserId, h.EventId })
            .HasDatabaseName(OpenHoldPerUserAndEventIndex)
            .IsUnique()
            .HasFilter(_isOpen);

        // The sweeper finds lapsed holds; the reconciler finds stuck checkouts.
        builder.HasIndex(static h => h.ExpiresAt)
            .HasDatabaseName("ix_holds_expires_at_active")
            .HasFilter(Sql.Is("status", HoldStatus.Active));
        builder.HasIndex(static h => h.PaymentDeadline)
            .HasDatabaseName("ix_holds_payment_deadline_confirming")
            .HasFilter(Sql.Is("status", HoldStatus.Confirming));
    }
}
