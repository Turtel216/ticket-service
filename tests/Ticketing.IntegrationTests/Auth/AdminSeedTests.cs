using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Auth;
using Ticketing.Infrastructure.Seeding;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests.Auth;

/// <summary>One Admin from configuration, in Development only.</summary>
public sealed class AdminSeedTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private const string AdminPassword = "admin password 123";

    private readonly string _email = AuthApi.NewEmail("admin");

    [Fact]
    public async Task In_development_the_configured_admin_is_seeded_and_can_log_in()
    {
        var response = await Start("Development").LoginAsync(_email, AdminPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = new JsonWebToken((await response.JsonAsync()).GetProperty("accessToken").GetString());
        token.GetClaim(JwtClaims.Role).Value.ShouldBe("Admin");
    }

    [Fact]
    public async Task Restarting_keeps_the_one_admin_and_its_password()
    {
        Start("Development");

        var client = Start("Development", password: "a different password");

        (await AccountsAsync()).ShouldHaveSingleItem().Role.ShouldBe(UserRole.Admin);
        (await client.LoginAsync(_email, AdminPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("Testing")]
    [InlineData("Production")]
    public async Task Outside_development_no_admin_is_seeded(string environment)
    {
        Start(environment);

        (await AccountsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public void A_misconfigured_admin_stops_the_host() =>
        Should.Throw<InvalidOperationException>(() => Start("Development", password: "short"))
            .Message.ShouldContain("at least 10 characters");

    /// <summary>Starts a host in <paramref name="environment"/>; seeding, where it applies, is done on return.</summary>
    private HttpClient Start(string environment, string password = AdminPassword) =>
        Api.WithWebHostBuilder(builder => builder
                .UseEnvironment(environment)
                .UseSetting($"{SeedOptions.SectionName}:{nameof(SeedOptions.AdminEmail)}", _email)
                .UseSetting($"{SeedOptions.SectionName}:{nameof(SeedOptions.AdminPassword)}", password))
                .CreateClient();

    private async Task<List<User>> AccountsAsync()
    {
        await using var db = CreateDbContext();
        var email = Email.Create(_email).Value();
        return await db.Users.Where(u => u.Email == email).ToListAsync(Ct);
    }
}
