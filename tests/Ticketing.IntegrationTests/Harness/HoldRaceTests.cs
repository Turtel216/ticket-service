using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Ticketing.IntegrationTests.Auth;
using Ticketing.IntegrationTests.Persistence;

namespace Ticketing.IntegrationTests.Holds;

/// <summary>
/// Many customers want the same seats at the same moment. The requests really run in
/// parallel, so who wins differs from run to run. These tests check the outcome and never the timing;
/// LostRaceTests shows each way to lose on its own.
/// </summary>
public sealed class HoldRaceTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    private readonly ServerLog _log = new();

    [Fact]
    public async Task Fifty_users_race_for_one_seat()
    {
        const int Rounds = 20;
        var clients = await CreateClientsAsync(count: 50, Rounds);

        foreach (var round in Enumerable.Range(1, Rounds))
        {
            var seeded = await SeedEventAsync(seatCount: 1);
            var seat = seeded.Seats[0].Id;

            var losers = await RaceAsync(round, seeded, clients.Select(client => new Attempt(client, [seat])));

            losers.Count.ShouldBe(49, $"round {round}");
            losers.ShouldAllBe(loser => loser.UnavailableSeatIds.SequenceEqual(new[] { seat }), $"round {round}");
        }
    }

    [Fact]
    public async Task Overlapping_multi_seat_holds_are_all_or_nothing()
    {
        const int Rounds = 20;
        var clients = await CreateClientsAsync(count: 2, Rounds);

        foreach (var round in Enumerable.Range(1, Rounds))
        {
            var seeded = await SeedEventAsync(seatCount: 3);
            var (first, shared, last) = (seeded.Seats[0].Id, seeded.Seats[1].Id, seeded.Seats[2].Id);

            var losers = await RaceAsync(
                round, seeded, new Attempt(clients[0], [first, shared]), new Attempt(clients[1], [shared, last]));

            losers.ShouldHaveSingleItem().UnavailableSeatIds.ShouldBe([shared], $"round {round}");
        }
    }

    [Fact]
    public async Task Reversed_seat_order_does_not_deadlock()
    {
        const int Rounds = 100;
        var clients = await CreateClientsAsync(count: 2, Rounds);

        foreach (var round in Enumerable.Range(1, Rounds))
        {
            var seeded = await SeedEventAsync(seatCount: 2);
            var (first, second) = (seeded.Seats[0].Id, seeded.Seats[1].Id);

            var losers = await RaceAsync(
                round, seeded, new Attempt(clients[0], [first, second]), new Attempt(clients[1], [second, first]));

            losers.ShouldHaveSingleItem().UnavailableSeatIds
                .ShouldBe([.. new[] { first, second }.Order()], $"round {round}");
        }

        _log.Events.ShouldNotBeEmpty("an empty log would prove nothing");
        _log.Deadlocks.ShouldBeEmpty();
    }

    /// <summary>
    /// Sends every attempt at once and checks what holds for any race: one attempt gets all its seats, the
    /// others answer 409 and leave nothing behind. Returns the losers.
    /// </summary>
    private async Task<IReadOnlyList<Answer>> RaceAsync(int round, Seeded seeded, params IEnumerable<Attempt> attempts)
    {
        var answers = await Race.RunAsync(attempts.Select(attempt => (Func<Task<Answer>>)(() => SendAsync(seeded.Event.Id, attempt))));

        var winner = answers.Where(static a => a.Status == HttpStatusCode.Created).ShouldHaveSingleItem($"round {round}");
        IReadOnlyList<Answer> losers = [.. answers.Where(a => a != winner)];
        losers.ShouldAllBe(
            static a => a.Status == HttpStatusCode.Conflict && a.Code == "seats_unavailable", $"round {round}");
        await ShouldHoldOnlyAsync(winner, round, seeded);
        await AssertInvariantsAsync();
        return losers;
    }

    /// <summary>The winner's hold is the event's only one, and exactly the winner's seats are taken.</summary>
    private async Task ShouldHoldOnlyAsync(Answer winner, int round, Seeded seeded)
    {
        await using var db = CreateDbContext();
        (await db.Holds.Where(h => h.EventId == seeded.Event.Id).Select(static h => (Guid?)h.Id).ToListAsync(Ct))
            .ShouldBe([winner.HoldId], $"round {round}");
        (await db.Seats.Where(s => s.EventId == seeded.Event.Id).ToDictionaryAsync(static s => s.Id, static s => s.HoldId, Ct))
            .ShouldBe(
                seeded.Seats.ToDictionary(
                    static seat => seat.Id,
                    seat => winner.SeatIds.Contains(seat.Id) ? winner.HoldId : null),
                ignoreOrder: true,
                $"round {round}");
    }

    private static async Task<Answer> SendAsync(Guid eventId, Attempt attempt)
    {
        using var response = await attempt.Client.CreateHoldAsync(eventId, attempt.SeatIds);
        var body = await response.JsonAsync();
        return new Answer(
            response.StatusCode,
            attempt.SeatIds,
            Find(body, "holdId")?.GetGuid(),
            Find(body, "code")?.GetString(),
            [.. Find(body, "unavailableSeatIds")?.EnumerateArray().Select(static id => id.GetGuid()) ?? []]);
    }

    private static JsonElement? Find(JsonElement body, string property) =>
        body.TryGetProperty(property, out var value) ? value : null;

    /// <summary>
    /// One client per new customer, on a host that lets each of them send one hold per round and that logs to
    /// the test. Each round needs an event of its own, since a customer has one open hold per event.
    /// </summary>
    private async Task<IReadOnlyList<HttpClient>> CreateClientsAsync(int count, int rounds)
    {
        var customers = await CreateUsersAsync(count);
        var host = Api.WithWebHostBuilder(builder => builder
            .UseSetting("RateLimits:HoldsPerUser", $"{rounds}")
            .ConfigureTestServices(services => services.AddSingleton<ILogEventSink>(_log)));
        return [.. customers.Select(customer =>
        {
            var client = host.CreateClient();
            client.DefaultRequestHeaders.Authorization = customer.Authorization;
            return client;
        })];
    }

    private sealed record Attempt(HttpClient Client, IReadOnlyList<Guid> SeatIds);

    private sealed record Answer(
        HttpStatusCode Status, IReadOnlyList<Guid> SeatIds, Guid? HoldId, string? Code, IReadOnlyList<Guid> UnavailableSeatIds);
}
