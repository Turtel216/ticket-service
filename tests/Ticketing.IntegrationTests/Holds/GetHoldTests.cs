using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ticketing.Domain.Holds;
using Ticketing.Domain.Users;
using Ticketing.IntegrationTests.Auth;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Holds;

/// <summary><c>GET /holds/{holdId}</c>: the owner reads a hold with its effective status.</summary>
public sealed class GetHoldTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task The_owner_reads_their_hold_with_its_seats_and_total()
    {
        var seeded = await SeedEventAsync(seatCount: 3);
        var client = CreateClient(await CreateUserAsync());
        var (first, second) = (seeded.Seats[0], seeded.Seats[1]);
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, second.Id, first.Id);

        var response = await client.GetHoldAsync(holdId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.JsonAsync();
        body.ShouldSatisfyAllConditions(
            () => body.GetProperty("holdId").GetGuid().ShouldBe(holdId),
            () => body.GetProperty("status").GetString().ShouldBe("Active"),
            () => body.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(Now + Policy.Duration),
            () => body.GetProperty("total").GetProperty("amount").GetInt64().ShouldBe(9000),
            () => body.GetProperty("total").GetProperty("currency").GetString().ShouldBe("EUR"),
            () => Seats(body).ShouldBe(new (Guid Id, string? Label)[] { (first.Id, "A-1-1"), (second.Id, "A-1-2") }
                .OrderBy(static s => s.Id)));
    }

    [Fact]
    public async Task A_lapsed_hold_reads_as_expired_before_any_sweep()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        Time.SetUtcNow(Now + Policy.Duration);

        var response = await client.GetHoldAsync(holdId);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.JsonAsync()).GetProperty("status").GetString().ShouldBe("Expired");
        await using var db = CreateDbContext();
        (await db.Holds.SingleAsync(Ct)).Status.ShouldBe(HoldStatus.Active, "reading a hold writes nothing");
    }

    [Fact]
    public async Task A_hold_with_a_second_left_still_reads_as_active()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var holdId = await client.HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);
        Time.SetUtcNow(Now + Policy.Duration - TimeSpan.FromSeconds(1));

        var response = await client.GetHoldAsync(holdId);

        (await response.JsonAsync()).GetProperty("status").GetString().ShouldBe("Active");
    }

    [Fact]
    public async Task Another_customers_hold_answers_404_not_found()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var holdId = await CreateClient(await CreateUserAsync()).HoldSeatsAsync(seeded.Event.Id, seeded.Seats[0].Id);

        var response = await CreateClient(await CreateUserAsync()).GetHoldAsync(holdId);

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task An_unknown_hold_answers_404_not_found()
    {
        var response = await CreateClient(await CreateUserAsync()).GetHoldAsync(Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task An_admin_gets_403_forbidden()
    {
        var response = await CreateClient(await CreateUserAsync(UserRole.Admin)).GetHoldAsync(Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401_unauthenticated()
    {
        var response = await CreateClient().GetHoldAsync(Guid.CreateVersion7());

        await ShouldBeProblemAsync(response, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task A_new_hold_points_its_location_at_itself()
    {
        var seeded = await SeedEventAsync(seatCount: 1);
        var client = CreateClient(await CreateUserAsync());
        var created = await client.CreateHoldAsync(seeded.Event.Id, seeded.Seats[0].Id);
        var holdId = (await created.JsonAsync()).GetProperty("holdId").GetGuid();

        created.Headers.Location.ShouldNotBeNull().AbsolutePath.ShouldBe($"/api/v1/holds/{holdId}");
        var fetched = await client.GetAsync(created.Headers.Location, Ct);
        fetched.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fetched.JsonAsync()).GetProperty("holdId").GetGuid().ShouldBe(holdId);
    }


    private static IEnumerable<(Guid Id, string? Label)> Seats(JsonElement body) =>
        body.GetProperty("seats").EnumerateArray()
            .Select(static s => (s.GetProperty("seatId").GetGuid(), s.GetProperty("label").GetString()));

    private static async Task ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        (await response.JsonAsync()).GetProperty("code").GetString().ShouldBe(code);
    }

}
