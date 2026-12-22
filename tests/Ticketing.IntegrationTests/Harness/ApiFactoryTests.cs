using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Ticketing.Infrastructure.Background;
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

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task The_background_sweep_runs_only_when_asked_for(bool sweepInBackground, int services)
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase, new FakeTimeProvider(Now), sweepInBackground);

        api.Services.GetServices<IHostedService>().OfType<HoldExpiryService>().Count().ShouldBe(services);
    }

}
