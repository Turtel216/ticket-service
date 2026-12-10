using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Harness;

/// <summary>The factory hosts the real API with the tests clock in place of the system one.</summary>
public sealed class ApiFactoryTests
{
    [Fact]
    public async Task The_given_clock_is_the_only_clock_the_api_can_resolve()
    {
        var time = new FakeTimeProvider(Now);
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase, time);

        api.Services.GetServices<TimeProvider>().ShouldHaveSingleItem().ShouldBeSameAs(time);
    }

    [Fact]
    public async Task Disposing_the_factory_stps_the_hosts_derived_from_it()
    {
        var api = new ApiFactory(ApiFactory.UnreachableDatabase);
        var derived = api.WithWebHostBuilder(static _ => { });
        var services = derived.Services;

        await api.DisposeAsync();

        Should.Throw<ObjectDisposedException>(() => services.GetRequiredService<TimeProvider>());
    }
}
