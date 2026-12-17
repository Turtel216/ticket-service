using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests;

/// <summary>
/// Base for tests that use the database. Each test starts on an empty, migrated
/// database and a fake clock stopped at <see cref="Seeded.Now"/>, and reaches the real API host through
/// <see cref="Api"/>, which runs on that same clock.
/// </summary>
public abstract class IntegrationTest : IAsyncLifetime
{
    // hash the one test password once per run and not once per user for speed.
    private static string? _passwordHash;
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

    protected async Task<TestUser> CreateUserAsync(UserRole role = UserRole.Customer) =>
        (await CreateUsersAsync(1, role))[0];

    /// <summary>Saves <paramref name="count"/> users in one write, for tests that need a crowd, such as a race.</summary>
    protected async Task<IReadOnlyList<TestUser>> CreateUsersAsync(int count, UserRole role = UserRole.Customer)
    {
        var passwordHash = _passwordHash ??= Api.Services.GetRequiredService<IPasswordHasher>().Hash(AuthApi.Password);
        var tokens = Api.Services.GetRequiredService<ITokenIssuer>();
        var now = Time.GetUtcNow();

        IReadOnlyList<User> users =
        [
        .. Enumerable.Range(0, count).Select(_ => User.Register(
                    Email.Create(AuthApi.NewEmail(role.ToString().ToLowerInvariant())).Value(), passwordHash, role, now
                    )),
        ];

        await using var db = CreateDbContext();
        db.Users.AddRange(users);
        await db.SaveChangesAsync(Ct);
        return [.. users.Select(user => new TestUser(user.Id, user.Email.Value, role, tokens.Issue(user).AccessToken))];
    }

    /// <summary>
    /// Saves an on sale event starting 30 days from the test's clock,
    /// with <paramref name="seatCount"/> seats priced 45.00, and a customer to hold them for. Put seats in other states with <see cref="Events.SeatStates"/>.
    /// </summary>
    protected Task<Seeded> SeedEventAsync(int seatCount = 3) => Seeded.SaveAsync(Postgres, seatCount, Time.GetUtcNow());

    /// <summary>
    /// A client of the API that sends <paramref name="user"/>s token, or no token at all./// </summary>
    protected HttpClient CreateClient(TestUser? user = null)
    {
        var client = Api.CreateClient();
        client.DefaultRequestHeaders.Authorization = user?.Authorization;
        return client;
    }

    // Reset before rather than after, so a failed test leaves its rows behind to look at.
    public async ValueTask InitializeAsync() => await Postgres.ResetAsync(Ct);

    /// <summary>
    /// A client of a host variant whose first SaveChanges waits for <paramref name="rival"/> to commit: after the
    /// request has read its rows, before it writes them back. Lets a test lose a race every run (<see cref="BeforeSaveInterceptor"/>).
    /// </summary>
    protected HttpClient ClientInterruptedBy(TestUser user, Func<CancellationToken, Task> rival)
    {
        var interceptor = new BeforeSaveInterceptor(rival);
        var client = Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor))))
            .CreateClient();
        client.DefaultRequestHeaders.Authorization = user.Authorization;
        return client;
    }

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
