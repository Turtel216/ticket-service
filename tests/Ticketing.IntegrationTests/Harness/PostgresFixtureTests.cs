using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Events;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Harness;

/// <summary>Respawn empties the shared database between tests and leaves the schema alone.</summary>
public sealed class PostgresFixtureTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task Reset_deletes_every_row_and_keeps_the_migrations()
    {
        var seeded = await SaveAsync(Postgres, seatCount: 3);
        await Postgres.HoldAsync(seeded.Event.Id, [seeded.Seats[0].Id], Now);
        await Postgres.SellAsync(seeded.Event.Id, [seeded.Seats[1].Id], Now);
        await using var db = CreateDbContext();
        var before = await RowCountsAsync(db);
        before.ShouldNotBeEmpty();
        before.ShouldAllBe(static table => table.Rows > 0, "every table has rows to delete");

        await Postgres.ResetAsync(Ct);

        (await RowCountsAsync(db)).ShouldAllBe(static table => table.Rows == 0);
        (await db.Database.GetAppliedMigrationsAsync(Ct)).ShouldNotBeEmpty();
    }

    /// <summary>Every table of the schema, so a table added later is covered without touching this test.</summary>
    private static Task<List<TableRows>> RowCountsAsync(AppDbContext db) =>
        db.Database.SqlQuery<TableRows>($"""
            SELECT table_name AS "Table",
                   (xpath('/row/rows/text()', query_to_xml(
                       format('SELECT count(*) AS rows FROM %I.%I', table_schema, table_name), false, true, '')))[1]::text::int AS "Rows"
            FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> {HistoryRepository.DefaultTableName}
            """).ToListAsync(Ct);

    private sealed record TableRows(string Table, int Rows);
}
