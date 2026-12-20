using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Holds;


namespace Ticketing.IntegrationTests.RateLimiting;

/// <summary>
/// Fixed one-minute windows: 10 hold requests per user and 5 login attempts per client
/// IP address. Every request in the window
/// counts, whatever it answers. The windows run on the real clock, which no test here comes near.
/// </summary>
public sealed class RateLimitTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private const int HoldsPerUser = 10;
    private const int LoginsPerIp = 5;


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

    [Fact]
    public async Task The_sixth_login_from_one_address_within_a_minute_answers_429_even_with_the_right_password()
    {
        var user = await CreateUserAsync();
        var client = CreateClient();

        var allowed = await SendAsync(LoginsPerIp, () => client.LoginAsync(user.Email, "wrong horse battery"));
        var response = await client.LoginAsync(user.Email);

        allowed.ShouldAllBe(static r => r.StatusCode == HttpStatusCode.Unauthorized);
        await ShouldBeRateLimitedAsync(response);
    }

    [Fact]
    public async Task Each_address_has_a_login_budget_of_its_own()
    {
        var user = await CreateUserAsync();
        var api = Api.WithWebHostBuilder(static builder => builder.ConfigureServices(
            static services => services.AddTransient<IStartupFilter, ClientAddressFromHeader>()));
        var (spent, fresh) = (api.CreateClient(), api.CreateClient());
        spent.DefaultRequestHeaders.Add(ClientAddressFromHeader.Header, "203.0.113.1");
        fresh.DefaultRequestHeaders.Add(ClientAddressFromHeader.Header, "203.0.113.2");
        await SendAsync(LoginsPerIp, () => spent.LoginAsync(user.Email, "wrong horse battery"));

        var response = await fresh.LoginAsync(user.Email);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await ShouldBeRateLimitedAsync(await spent.LoginAsync(user.Email));
    }

    [Fact]
    public async Task Registering_does_not_spend_the_login_budget()
    {
        var client = CreateClient();
        await SendAsync(LoginsPerIp, () => client.RegisterAsync(AuthApi.NewEmail()));

        var response = await client.LoginAsync((await CreateUserAsync()).Email);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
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

/// <summary>
/// Sets the request's client address from a header, which the in-memory test server otherwise leaves empty, so
/// a test can send requests from several addresses.
/// </summary>
internal sealed class ClientAddressFromHeader : IStartupFilter
{
    public const string Header = "X-Test-Client-Address";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(static (http, nextMiddleware) =>
        {
            if (http.Request.Headers[Header] is [{ } address])
            {
                http.Connection.RemoteIpAddress = IPAddress.Parse(address);
            }

            return nextMiddleware(http);
        });
        next(app);
    };
}

internal static class RateLimitedCalls
{
    /// <summary>A hold request that reaches the handler and fails there (404) without writing anything.</summary>
    public static Task<HttpResponseMessage> CreateHoldOfUnknownEventAsync(this HttpClient client) =>
        client.CreateHoldAsync(Guid.CreateVersion7(), Guid.CreateVersion7());
}
