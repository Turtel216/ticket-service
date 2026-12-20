using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Bookings;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;

namespace Ticketing.Application.Abstractions;

/// <summary>
/// The unit of work handlers talk to. <see cref="DbSet{TEntity}"/> is already a repository,
/// so there is no repository layer on top.
/// </summary>
public interface IAppDbContext
{
    DbSet<Event> Events { get; }

    DbSet<Seat> Seats { get; }

    DbSet<Hold> Holds { get; }

    DbSet<Booking> Bookings { get; }

    DbSet<Payment> Payments { get; }

    DbSet<User> Users { get; }

    /// <summary>Writes every tracked change in one transaction.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Forgets every tracked entity and its unsaved changes, as after a write that was rolled back, so the
    /// next read starts from what the database holds.
    /// </summary>
    void DiscardChanges();

}
