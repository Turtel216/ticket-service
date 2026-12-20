using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Persistence;

/// <summary>
/// the database enforces every invariant it can.
/// </summary>
/// <exception cref="ConcurrencyConflictException">
/// A row's version (<c>xmin</c>) changed since it was read; the whole write was rolled back.
/// </exception>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Event> Events => Set<Event>();

    public DbSet<Seat> Seats => Set<Seat>();

    public DbSet<Hold> Holds => Set<Hold>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Payment> Payments => Set<Payment>();

    /// <summary>
    /// Provider errors that a handler answers with an error code
    /// leave as Application exceptions, so handlers never see Npgsql types.
    /// </summary>
    /// <exception cref="UniqueConstraintException">The write broke a unique index.</exception>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException(e);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: { } constraint,
        })
        {
            throw new UniqueConstraintException(constraint, e);
        }
    }

    public void DiscardChanges() => ChangeTracker.Clear();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        // Enums as text, readable in psql and Seq.
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}
