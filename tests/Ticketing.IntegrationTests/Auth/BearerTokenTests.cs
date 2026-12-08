using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ticketing.Api.Auth;
using Ticketing.Api.ErrorHandling;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Auth;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Auth;

/// <summary>The API accepts its own unexpired tokens, and the role policies sort callers.</summary>
public sealed class BearerTokenTests : IAsyncDisposable
{
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ApiFactory _host;
    private readonly WebApplicationFactory<Program> _api;

    public BearerTokenTests(PostgresFixture postgres)
    {
        _host = new ApiFactory(postgres.ConnectionString, _time);
        _api = _host.WithWebHostBuilder(static builder =>
            builder.ConfigureServices(static services => services.AddTransient<IStartupFilter, ProtectedEndpoints>()));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_without_a_token_answers_401_unauthenticated()
    {
        var response = await GetAsync(ProtectedEndpoints.SignedIn, token: null);

        await ShouldBeProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
        response.Headers.WwwAuthenticate.ShouldContain(static header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task A_token_from_login_identifies_the_caller()
    {
        var client = _api.CreateClient();
        var email = AuthApi.NewEmail();
        var userId = (await (await client.RegisterAsync(email)).JsonAsync()).GetProperty("id").GetString();
        var token = (await (await client.LoginAsync(email)).JsonAsync()).GetProperty("accessToken").GetString();

        var response = await GetAsync(ProtectedEndpoints.SignedIn, token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe(userId);
    }

    [Theory]
    [InlineData(UserRole.Customer, ProtectedEndpoints.Customers, HttpStatusCode.OK)]
    [InlineData(UserRole.Customer, ProtectedEndpoints.Admins, HttpStatusCode.Forbidden)]
    [InlineData(UserRole.Admin, ProtectedEndpoints.Admins, HttpStatusCode.OK)]
    [InlineData(UserRole.Admin, ProtectedEndpoints.Customers, HttpStatusCode.Forbidden)]
    public async Task Each_policy_admits_only_its_role(UserRole role, string path, HttpStatusCode expected)
    {
        var response = await GetAsync(path, Tokens.For(role, _time));

        response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_caller_without_the_role_gets_a_forbidden_problem() =>
        await ShouldBeProblemAsync(
            await GetAsync(ProtectedEndpoints.Admins, Tokens.For(UserRole.Customer, _time)),
            HttpStatusCode.Forbidden,
            "forbidden");

    [Theory]
    [InlineData(60 * 60 + 29, HttpStatusCode.OK)]            // past exp, inside the 30 s clock skew
    [InlineData(60 * 60 + 30, HttpStatusCode.Unauthorized)]
    public async Task A_token_stops_working_when_it_expires_on_the_apis_clock(int secondsLater, HttpStatusCode expected)
    {
        var token = Tokens.For(UserRole.Customer, _time);

        _time.Advance(TimeSpan.FromSeconds(secondsLater));

        (await GetAsync(ProtectedEndpoints.SignedIn, token)).StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_answers_401() =>
        await ShouldBeProblemAsync(
            await GetAsync(ProtectedEndpoints.SignedIn, Tokens.For(UserRole.Admin, _time, signingKey: new string('k', 32))),
            HttpStatusCode.Unauthorized,
            "unauthenticated");

    [Fact]
    public async Task A_malformed_token_answers_401() =>
        (await GetAsync(ProtectedEndpoints.SignedIn, "not.a.token")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    public async ValueTask DisposeAsync()
    {
        await _api.DisposeAsync();
        await _host.DisposeAsync();
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return await _api.CreateClient().SendAsync(request, Ct);
    }

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await response.JsonAsync()).GetProperty(ProblemDetailsMapper.CodeKey).GetString().ShouldBe(code);
    }

    /// <summary>
    /// Routes behind each policy, mounted after the app's pipeline so its error handling wraps them. They
    /// match after the app's own routing has run, so they need their own authentication and authorization
    /// steps; both use the app's registered JwtBearer options and policies, which are what is under test.
    /// </summary>
    private sealed class ProtectedEndpoints : IStartupFilter
    {
        public const string SignedIn = "/test/signed-in";
        public const string Customers = "/test/customers";
        public const string Admins = "/test/admins";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseEndpoints(static endpoints =>
            {
                endpoints.MapGet(SignedIn, static (HttpContext http) => http.User.FindFirst(JwtClaims.Subject)?.Value)
                    .RequireAuthorization();
                endpoints.MapGet(Customers, static () => "ok").RequireAuthorization(AuthPolicies.Customer);
                endpoints.MapGet(Admins, static () => "ok").RequireAuthorization(AuthPolicies.Admin);
            });
        };
    }
}
