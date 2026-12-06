using System.Net;

namespace Ticketing.IntegrationTests.Health;

public sealed class HealthEndpointTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Live_answers_200_even_without_a_database()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        var response = await api.CreateClient().GetAsync(new Uri("/health/live", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ready_answers_200_when_the_database_answers()
    {
        await using var api = new ApiFactory(postgres.ConnectionString);

        var response = await api.CreateClient().GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("Healthy");
    }

    [Fact]
    public async Task Ready_answers_503_when_the_database_is_unreachable()
    {
        await using var api = new ApiFactory(ApiFactory.UnreachableDatabase);

        var response = await api.CreateClient().GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("Unhealthy");
    }
}
