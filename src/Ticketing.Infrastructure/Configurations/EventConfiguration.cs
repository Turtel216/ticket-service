using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Events;

namespace Ticketing.Infrastructure.Persistence.Configurations;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("events", static table =>
        {
            table.HasCheckConstraint("ck_events_status", Sql.IsDefined<EventStatus>("status"));
            table.HasCheckConstraint("ck_events_starts_after_creation", "starts_at > created_at");
        });

        builder.HasKey(static e => e.Id);
        builder.Property(static e => e.Id).ValueGeneratedNever();

        // Get-only properties are not mapped by convention.
        builder.Property(static e => e.Name);
        builder.Property(static e => e.Venue);
        builder.Property(static e => e.StartsAt);
        builder.Property(static e => e.CreatedAt);
    }
}
