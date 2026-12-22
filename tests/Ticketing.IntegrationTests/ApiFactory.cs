using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Ticketing.Infrastructure.Auth;
using Ticketing.Infrastructure.Background;
using Ticketing.Infrastructure.Persistence;

namespace Ticketing.IntegrationTests;

/// <summary>
///  The real API host in memory, wired to the given database. Runs in the Testing enviroment,
///  so no Development-only settings or seeding apply. Pass a clock to control time, such as a FakeTimeProvider.
///  The background sweep is off unless asked for, so it cannot change rows behind a test's back.
/// </summary>
public sealed class ApiFactory(string connectionString, TimeProvider? time = null, bool sweepInBackground = false)
    : WebApplicationFactory<Program>
{
    /// <summary>
    /// Refuses connections at once, for tests of how the API behaves without its database.
    /// </summary>
    public const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";


    /// <summary>The HS256 key the API signs and validates with, for tests that forge their own tokens.</summary>
    public const string SigningKey = "integration-tests-signing-key-0123456789";
    protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
        .UseEnvironment("Testing")
        .UseSetting($"ConnectionStrings:{AppDbContextOptions.ConnectionStringName}", connectionString)
        .UseSetting($"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKey)}", SigningKey)
        .ConfigureTestServices(services =>
                {
                    if (time is not null)
                    {
                        services.Replace(ServiceDescriptor.Singleton(time));
                    }

                    if (!sweepInBackground)
                    {
                        services.Remove(services.Single(static service => service.ImplementationType == typeof(HoldExpiryService)));
                    }

                });
}


