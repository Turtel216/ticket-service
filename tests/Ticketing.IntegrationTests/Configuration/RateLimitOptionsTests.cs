using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ticketing.Api.RateLimiting;

namespace Ticketing.IntegrationTests.Configuration;

/// <summary>The <c>RateLimits</c> settings bind and are checked at startup.</summary>
public sealed class RateLimitOptionsTests
{
    [Fact]
    public async Task Without_settings_the_limits_are_the_default()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        var limits = api.Services.GetRequiredService<IOptions<RateLimitOptions>>().Value;

        (limits.HoldsPerUser, limits.LoginsPerIp).ShouldBe((10, 5));
    }

    [Theory]
    [InlineData("RateLimits:HoldsPerUser", "0")]
    public async Task A_value_out_of_range_stops_the_host(string key, string value)
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        Should.Throw<OptionsValidationException>(() => api.WithWebHostBuilder(builder => builder.UseSetting(key, value)).Services)
            .Message.ShouldContain(key.Split(':')[1]);
    }
}
