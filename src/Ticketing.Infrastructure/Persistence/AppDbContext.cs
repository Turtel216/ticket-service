using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Events;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Persistence;

/// <summary>
/// the database enforces every invariant it can.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Event> Events => Set<Event>();

    public DbSet<User> USers => Set<User>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        // Enums as text, readable in psql and Seq.
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}
