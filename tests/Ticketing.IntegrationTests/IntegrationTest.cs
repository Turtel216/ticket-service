using Microsoft.Extensions.Time.Testing;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests;

/// <summary>
/// Base for tests that use the database. Each test starts on an empty, migrated
/// database and a fake clock stopped at <see cref="Seeded.Now"/>, and reaches the real API host through
/// <see cref="Api"/>, which runs on that same clock.
/// </summary>
public abstract class IntegrationTest : IAsyncLifetime
{
    protected IntegrationTest(PostgresFixture postgres)
    {
        Postgres = postgres;
        Api = new ApiFactory(postgres.ConnectionString, Time);
    }

    protected PostgresFixture Postgres { get; }

    /// <summary>The one clock of the test and the API. Advance it instead of waiting.</summary>
    protected FakeTimeProvider Time { get; } = new(Seeded.Now);

    /// <summary>
    /// The API host, started on first use. Derive variants with <c>WithWebHostBuilder</c>: the factory
    /// disposes them along with itself.
    /// </summary>
    protected ApiFactory Api { get; }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A fresh unit of work on the test database, as a request would get one.</summary>
    protected AppDbContext CreateDbContext() => Postgres.CreateDbContext();

    // Reset before rather than after, so a failed test leaves its rows behind to look at.
    public async ValueTask InitializeAsync() => await Postgres.ResetAsync(Ct);

    /// <summary>
    /// Fails the test if the database breaks an invariant on the test's clock. Runs
    /// after every test on its own; call it mid-test too, such as between the rounds of a race.
    /// </summary>
    protected Task AssertInvariantsAsync() => Invariants.AssertAsync(Postgres, Time.GetUtcNow(), Ct);
    public async ValueTask DisposeAsync()
    {
        try
        {
            await AssertInvariantsAsync();
        }
        finally
        {
            await Api.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
