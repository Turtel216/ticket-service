using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ticketing.Domain.Holds;

namespace Ticketing.IntegrationTests.Configuration;

/// <summary>The <c>Holds</c> settings reach the domain as its <see cref="HoldPolicy"/>.</summary>
public sealed class HoldOptionsTests
{
    [Fact]
    public async Task Without_settings_the_policy_has_its_defaults()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        api.Services.GetRequiredService<HoldPolicy>().ShouldBe(HoldPolicy.Default);
    }

    [Fact]
    public async Task Settings_override_the_defaults()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        var policy = api.WithWebHostBuilder(static builder => builder
                .UseSetting("Holds:Duration", "00:05:00")
                .UseSetting("Holds:PaymentWindow", "00:01:00")
                .UseSetting("Holds:MaxSeats", "4"))
            .Services.GetRequiredService<HoldPolicy>();

        policy.ShouldBe(new HoldPolicy(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1), maxSeats: 4));
    }

    [Theory]
    [InlineData("Holds:Duration", "00:00:30")]
    [InlineData("Holds:PaymentWindow", "00:00:00")]
    [InlineData("Holds:MaxSeats", "0")]
    public async Task A_value_out_of_range_stops_the_host(string key, string value)
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        Should.Throw<OptionsValidationException>(() => api.WithWebHostBuilder(builder => builder.UseSetting(key, value)).Services)
            .Message.ShouldContain(key.Split(':')[1]);
    }
}
