using System.Net;
using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Users;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests.Auth;

public sealed class RegisterTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly ApiFactory _api = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Registering_creates_a_customer_with_a_normalized_email_and_a_hashed_password()
    {
        var email = AuthApi.NewEmail();

        var response = await _api.CreateClient().RegisterAsync($"  {email.ToUpperInvariant()} ");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.JsonAsync();
        body.GetProperty("email").GetString().ShouldBe(email);
        var user = await FindAsync(body.GetProperty("id").GetGuid());
        (user.Email.Value, user.Role).ShouldBe((email, UserRole.Customer));
        user.PasswordHash.ShouldNotContain(AuthApi.Password);
    }

    [Fact]
    public async Task The_role_cannot_be_chosen_by_the_caller()
    {
        var response = await _api.CreateClient().RegisterAsync(
            new { email = AuthApi.NewEmail(), password = AuthApi.Password, role = "Admin" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await FindAsync((await response.JsonAsync()).GetProperty("id").GetGuid())).Role.ShouldBe(UserRole.Customer);
    }

    [Fact]
    public async Task Registering_an_email_again_in_any_case_answers_409_email_taken()
    {
        var email = AuthApi.NewEmail();
        var client = _api.CreateClient();
        (await client.RegisterAsync(email)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var response = await client.RegisterAsync(email.ToUpperInvariant(), "another password");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("email_taken");
    }

    [Fact]
    public async Task Parallel_sign_ups_with_one_email_create_one_account()
    {
        var email = AuthApi.NewEmail();
        var client = _api.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.RegisterAsync(email)));

        responses.Count(static r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(static r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(7);
        await using var db = postgres.CreateDbContext();
        (await db.Users.CountAsync(u => u.Email == Email.Create(email).Value(), Ct)).ShouldBe(1);
    }

    [Theory]
    [InlineData("not-an-email", AuthApi.Password)]
    [InlineData("ann@example.com", "too short")]
    public async Task Invalid_email_or_password_answers_400_validation_failed(string email, string password)
    {
        var response = await _api.CreateClient().RegisterAsync(email, password);

        await ShouldBeValidationFailedAsync(response);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{ "email": "ann@example.com" }""")]
    [InlineData("""{ "password": "correct horse battery" }""")]
    [InlineData("""{ "email": null, "password": "correct horse battery" }""")]
    public async Task A_missing_field_answers_400_validation_failed(string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _api.CreateClient().PostAsync(new Uri("/api/v1/auth/register", UriKind.Relative), content, Ct);

        await ShouldBeValidationFailedAsync(response);
    }

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static async Task ShouldBeValidationFailedAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe("validation_failed");
    }

    private async Task<User> FindAsync(Guid id)
    {
        await using var db = postgres.CreateDbContext();
        return await db.Users.SingleAsync(u => u.Id == id, Ct);
    }
}
