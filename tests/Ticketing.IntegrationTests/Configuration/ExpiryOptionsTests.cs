using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ticketing.Infrastructure.Configuration;

namespace Ticketing.IntegrationTests.Configuration;

/// <summary>The Expiry settings size the sweep.</summary>
public sealed class ExpiryOptionsTests
{
    [Fact]
    public async Task Without_settings_a_sweep_runs_every_15_seconds_over_1000_rows()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        var options = api.Services.GetRequiredService<IOptions<ExpiryOptions>>().Value;

        options.Interval.ShouldBe(TimeSpan.FromSeconds(15));
        options.BatchSize.ShouldBe(1_000);
    }

    [Fact]
    public async Task Settings_override_the_defaults()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        var options = api.WithWebHostBuilder(static builder => builder
                .UseSetting("Expiry:Interval", "00:01:00")
                .UseSetting("Expiry:BatchSize", "50"))
            .Services.GetRequiredService<IOptions<ExpiryOptions>>().Value;

        options.Interval.ShouldBe(TimeSpan.FromMinutes(1));
        options.BatchSize.ShouldBe(50);
    }

    [Theory]
    [InlineData("Expiry:Interval", "00:00:00")]
    [InlineData("Expiry:BatchSize", "0")]
    public async Task A_value_out_of_range_stops_the_host(string key, string value)
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        Should.Throw<OptionsValidationException>(() => api.WithWebHostBuilder(builder => builder.UseSetting(key, value)).Services)
            .Message.ShouldContain(key.Split(':')[1]);
    }
}
