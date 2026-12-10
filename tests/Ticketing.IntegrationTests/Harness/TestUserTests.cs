using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Auth;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Events;
using static Ticketing.IntegrationTests.Events.EventsApi;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Harness;

/// <summary>The harnesss users are real accounts with real tokens.</summary>
public sealed class TestUserTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task A_created_user_is_saved_and_can_log_in()
    {
        var user = await CreateUserAsync();

        await using var db = CreateDbContext();
        var saved = await db.Users.SingleAsync(u => u.Id == user.Id, Ct);
        saved.Email.Value.ShouldBe(user.Email);
        saved.Role.ShouldBe(UserRole.Customer);
        (await CreateClient().LoginAsync(user.Email)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_token_names_the_saved_user_and_its_role_and_expires_on_the_tests_clock()
    {
        var admin = await CreateUserAsync(UserRole.Admin);

        var token = new JsonWebToken(admin.AccessToken);
        token.Subject.ShouldBe(admin.Id.ToString());
        token.GetClaim(JwtClaims.Role).Value.ShouldBe(nameof(UserRole.Admin));
        new DateTimeOffset(token.ValidTo, TimeSpan.Zero).ShouldBe(Now.AddHours(1));
    }

    [Theory]
    [InlineData(UserRole.Admin, HttpStatusCode.Created)]
    [InlineData(UserRole.Customer, HttpStatusCode.Forbidden)]
    public async Task A_client_for_a_user_sends_its_token(UserRole role, HttpStatusCode expected)
    {
        var user = await CreateUserAsync(role);

        var response = await CreateClient(user).CreateEventAsync(NewEvent(Now, Section("A", Row("1", 1))), token: null);

        response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_crowd_of_users_are_distinct_accounts()
    {
        var users = await CreateUsersAsync(5);

        users.Select(static user => user.Id).ShouldBeUnique();
        users.Select(static user => user.Email).ShouldBeUnique();
        await using var db = CreateDbContext();
        (await db.Users.CountAsync(Ct)).ShouldBe(5);
    }
}
