using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Persistence;

/// <summary>
/// the database enforces every invariant it can.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Event> Events => Set<Event>();

    public DbSet<Seat> Seats => Set<Seat>();

    public DbSet<Hold> Holds => Set<Hold>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Payment> Payments => Set<Payment>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        // Enums as text, readable in psql and Seq.
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}
