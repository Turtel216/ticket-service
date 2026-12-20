using System.Net;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Holds;

namespace Ticketing.IntegrationTests.RateLimiting;

/// <summary>
/// Fixed one-minute windows: 10 hold requests per user. Every request in the window
/// counts, whatever it answers. The windows run on the real clock, which no test here comes near.
/// </summary>
public sealed class RateLimitTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private const int HoldsPerUser = 10;

    [Fact]
    public async Task The_eleventh_hold_request_of_a_user_within_a_minute_answers_429_rate_limited()
    {
        var client = CreateClient(await CreateUserAsync());

        var allowed = await SendAsync(HoldsPerUser, () => client.CreateHoldOfUnknownEventAsync());
        var response = await client.CreateHoldOfUnknownEventAsync();

        allowed.ShouldAllBe(static r => r.StatusCode == HttpStatusCode.NotFound, "a failed request counts as well");
        await ShouldBeRateLimitedAsync(response);
    }

    [Fact]
    public async Task Each_user_has_a_hold_budget_of_their_own()
    {
        var users = await CreateUsersAsync(2);
        var (spent, fresh) = (CreateClient(users[0]), CreateClient(users[1]));
        await SendAsync(HoldsPerUser, () => spent.CreateHoldOfUnknownEventAsync());

        var response = await fresh.CreateHoldOfUnknownEventAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_hold_budget_follows_the_settings()
    {
        var user = await CreateUserAsync();
        var client = Api.WithWebHostBuilder(static builder => builder.UseSetting("RateLimits:HoldsPerUser", "2")).CreateClient();
        client.DefaultRequestHeaders.Authorization = user.Authorization;

        await SendAsync(2, () => client.CreateHoldOfUnknownEventAsync());
        var response = await client.CreateHoldOfUnknownEventAsync();

        await ShouldBeRateLimitedAsync(response);
    }

    /// <summary>One request after another, so each is counted before the next is sent.</summary>
    private static async Task<IReadOnlyList<HttpResponseMessage>> SendAsync(int count, Func<Task<HttpResponseMessage>> send)
    {
        var responses = new List<HttpResponseMessage>(count);
        foreach (var _ in Enumerable.Range(0, count))
        {
            responses.Add(await send());
        }

        return responses;
    }

    private static async Task ShouldBeRateLimitedAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("rate_limited");
        response.Headers.RetryAfter?.Delta.ShouldNotBeNull().ShouldBeInRange(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
    }
}

internal static class RateLimitedCalls
{
    /// <summary>A hold request that reaches the handler and fails there (404) without writing anything.</summary>
    public static Task<HttpResponseMessage> CreateHoldOfUnknownEventAsync(this HttpClient client) =>
        client.CreateHoldAsync(Guid.CreateVersion7(), Guid.CreateVersion7());
}
