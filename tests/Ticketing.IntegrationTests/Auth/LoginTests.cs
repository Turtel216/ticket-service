using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Ticketing.Infrastructure.Auth;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Auth;

public sealed class LoginTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly ApiFactory _api = new(postgres.ConnectionString, new FakeTimeProvider(Now));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_right_password_returns_a_sixty_minute_token_for_the_user()
    {
        var (client, email, userId) = await RegisteredAsync();

        var response = await client.LoginAsync($" {email.ToUpperInvariant()}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.JsonAsync();
        body.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(Now.AddMinutes(60));
        var token = new JsonWebToken(body.GetProperty("accessToken").GetString());
        token.GetClaim(JwtClaims.Subject).Value.ShouldBe(userId.ToString());
        token.GetClaim(JwtClaims.Email).Value.ShouldBe(email);
        token.GetClaim(JwtClaims.Role).Value.ShouldBe("Customer");
    }

    [Fact]
    public async Task A_wrong_password_an_unknown_email_and_a_malformed_email_get_the_same_401()
    {
        var (client, email, _) = await RegisteredAsync();

        var failures = await Task.WhenAll(
            client.LoginAsync(email, "wrong horse battery"),
            client.LoginAsync(AuthApi.NewEmail("nobody")),
            client.LoginAsync("not-an-email"));

        failures.ShouldAllBe(static r => r.StatusCode == HttpStatusCode.Unauthorized);
        var bodies = await Task.WhenAll(failures.Select(static r => r.JsonAsync()));
        bodies.Select(WithoutTraceId).Distinct().ShouldHaveSingleItem()
            .ShouldContain("\"code\":\"invalid_credentials\"");
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{ "email": "ann@example.com" }""")]
    public async Task A_missing_field_answers_400_validation_failed(string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _api.CreateClient().PostAsync(new Uri("/api/v1/auth/login", UriKind.Relative), content, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("validation_failed");
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private async Task<(HttpClient Client, string Email, Guid UserId)> RegisteredAsync()
    {
        var client = _api.CreateClient();
        var email = AuthApi.NewEmail();
        var registered = await client.RegisterAsync(email);
        return (client, email, (await registered.JsonAsync()).GetProperty("id").GetGuid());
    }

    // The trace ID differs per request by design; everything else must match.
    private static string WithoutTraceId(JsonElement problem) =>
        JsonSerializer.Serialize(problem.EnumerateObject()
            .Where(static p => p.Name != "traceId")
            .ToDictionary(static p => p.Name, static p => p.Value));
}
