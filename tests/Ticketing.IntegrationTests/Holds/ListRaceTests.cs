using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ticketing.Domain.Events;
using Ticketing.Domain.Holds;
using Ticketing.Infrastructure.Persistence;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Events;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Holds;

/// <summary>
/// A hold that loses a seat between reading and writing it.
/// The rival commits at exactly that moment, every run, so these tests show the outcome rather than chase
/// the timing; the parallel race tests show the same under real load.
/// </summary>
public sealed class LostRaceTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task A_seat_taken_after_it_was_read_answers_409_listing_it_and_nothing_is_held()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var (free, contested) = (seeded.Seats[0], seeded.Seats[1]);
        var customer = await CreateUserAsync();
        var client = ClientInterruptedBy(customer, _ => Postgres.HoldAsync(seeded.Event.Id, [contested.Id], at: Now));

        var response = await client.CreateHoldAsync(seeded.Event.Id, free.Id, contested.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await response.JsonAsync();
        problem.GetProperty("code").GetString().ShouldBe("seats_unavailable");
        problem.GetProperty("unavailableSeatIds").EnumerateArray().Select(static id => id.GetGuid()).ShouldBe([contested.Id]);

        await using var db = CreateDbContext();
        (await db.Holds.AnyAsync(h => h.UserId == customer.Id, Ct)).ShouldBeFalse("the losing hold row is rolled back");
        (await db.Seats.SingleAsync(s => s.Id == free.Id, Ct)).Status.ShouldBe(SeatStatus.Available, "all or nothing");
    }

    [Fact]
    public async Task A_seat_that_changed_after_it_was_read_but_is_free_again_is_still_named()
    {
        var seeded = await SeedEventAsync(seatCount: 2);
        var (free, contested) = (seeded.Seats[0], seeded.Seats[1]);
        var client = ClientInterruptedBy(await CreateUserAsync(), ct => HoldAndReleaseAsync(seeded.Event.Id, contested.Id, ct));

        var response = await client.CreateHoldAsync(seeded.Event.Id, free.Id, contested.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.JsonAsync()).GetProperty("unavailableSeatIds").EnumerateArray().Select(static id => id.GetGuid())
            .ShouldBe([contested.Id]);
        await using var db = CreateDbContext();
        (await db.Seats.Where(s => s.EventId == seeded.Event.Id).ToListAsync(Ct))
            .ShouldAllBe(static s => s.Status == SeatStatus.Available);
    }

    /// <summary>A client of a host whose first SaveChanges waits for <paramref name="rival"/> to commit.</summary>
    private HttpClient ClientInterruptedBy(TestUser user, Func<CancellationToken, Task> rival)
    {
        var interceptor = new BeforeSaveInterceptor(rival);
        var client = Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(interceptor))))
            .CreateClient();
        client.DefaultRequestHeaders.Authorization = user.Authorization;
        return client;
    }

    /// <summary>Someone else holds the seat and lets it go again: it is free, at a new version.</summary>
    private async Task HoldAndReleaseAsync(Guid eventId, Guid seatId, CancellationToken cancellationToken)
    {
        await using var db = CreateDbContext();
        var @event = await db.Events.SingleAsync(e => e.Id == eventId, cancellationToken);
        var seats = await db.Seats.Where(s => s.Id == seatId).ToListAsync(cancellationToken);
        var rival = NewCustomer();
        var hold = Hold.Create(rival.Id, @event, seats, Policy, Now).Value();
        db.Users.Add(rival);
        db.Holds.Add(hold);
        await db.SaveChangesAsync(cancellationToken);

        // A second save: in one, holding and releasing would cancel out and leave the row untouched.
        hold.Release(seats, Now).Value();
        await db.SaveChangesAsync(cancellationToken);
    }
}
