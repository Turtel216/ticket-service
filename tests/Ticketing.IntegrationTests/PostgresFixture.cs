using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;
using Ticketing.Infrastructure.Persistence;

[assembly: AssemblyFixture(typeof(Ticketing.IntegrationTests.PostgresFixture))]

// Every test shares one database and starts by emptying it, so two tests running at once would delete each
// other's rows. Tests run one at a time; the race tests get their parallelism from many requests inside one test.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Ticketing.IntegrationTests;

/// <summary>
/// One PostgreSQL container per test run, migrated once with the real migrations, and emptied by Respawn
/// before each test. Never swap in the InMemory provider or SQLite: neither has
/// xmin, row locks or partial indexes.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();
    private Respawner? _respawner;

    public string ConnectionString => _container.GetConnectionString();

    /// <summary>A fresh unit of work, as a request would get one.</summary>
    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseTicketingDatabase(ConnectionString).Options);

    /// <summary>Deletes every row except the migration history, children before parents.</summary>
    public async Task ResetAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await (_respawner ?? throw new InvalidOperationException("The database is not migrated yet."))
            .ResetAsync(connection);
    }

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using (var db = CreateDbContext())
        {
            await db.Database.MigrateAsync();
        }

        await using var connection = await OpenAsync(CancellationToken.None);
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            TablesToIgnore = [new Table("public", HistoryRepository.DefaultTableName)],
        });
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
