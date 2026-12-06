using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Ticketing.Infrastructure.Persistence;

[assembly: AssemblyFixture(typeof(Ticketing.IntegrationTests.PostgresFixture))]

namespace Ticketing.IntegrationTests;

/// <summary>
/// One PostgreSQL container per test run, migrated once with the real migrations.
/// Never swap in the InMemory provider or SQLite: neither has xmin, row locks or partial indexes.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>A fresh unit of work, as a request would get one.</summary>
    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseTicketingDatabase(ConnectionString).Options);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
