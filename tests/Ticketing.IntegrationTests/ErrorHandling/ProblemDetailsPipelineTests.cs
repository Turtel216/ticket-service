using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Ticketing.Api.ErrorHandling;
using Ticketing.Domain.Holds;

namespace Ticketing.IntegrationTests.ErrorHandling;

/// <summary>Every error the running API writes is a problem with a code and the trace ID of its logs.</summary>
public sealed class ProblemDetailsPipelineTests(PostgresFixture postgres)
{
    private readonly ActivityTraceId _traceId = ActivityTraceId.CreateRandom();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unknown_route_answers_a_not_found_problem()
    {
        var (response, problem) = await GetAsync("/api/v1/no-such-route");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        problem.GetProperty("status").GetInt32().ShouldBe(404);
        problem.GetProperty("code").GetString().ShouldBe("not_found");
        problem.GetProperty("traceId").GetString().ShouldBe(_traceId.ToHexString());
    }

    [Fact]
    public async Task An_unhandled_exception_answers_a_500_problem_without_internals()
    {
        var (response, problem) = await GetAsync(TestEndpoints.Throw);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        problem.GetProperty("traceId").GetString().ShouldBe(_traceId.ToHexString());
        problem.TryGetProperty("code", out _).ShouldBeFalse();
        problem.GetRawText().ShouldNotContain(TestEndpoints.SecretMessage);
        problem.GetRawText().ShouldNotContain(nameof(InvalidOperationException));
    }

    [Fact]
    public async Task A_domain_error_answers_its_problem_with_the_trace_id()
    {
        var (response, problem) = await GetAsync(TestEndpoints.SeatsUnavailable);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        problem.GetProperty("code").GetString().ShouldBe("seats_unavailable");
        problem.GetProperty("unavailableSeatIds").Deserialize<Guid[]>().ShouldBe([TestEndpoints.LostSeat]);
        problem.GetProperty("traceId").GetString().ShouldBe(_traceId.ToHexString());
    }

    /// <summary>
    /// Sends a W3C traceparent, as a caller in a traced system would, so the expected trace ID is known.
    /// </summary>
    private async Task<(HttpResponseMessage Response, JsonElement Problem)> GetAsync(string path)
    {
        await using var api = new ApiFactory(postgres.ConnectionString).WithWebHostBuilder(static builder =>
            builder.ConfigureServices(static services => services.AddTransient<IStartupFilter, TestEndpoints>()));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add("traceparent", $"00-{_traceId.ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");

        var response = await api.CreateClient().SendAsync(request, Ct);
        return (response, await response.Content.ReadFromJsonAsync<JsonElement>(Ct));
    }

    /// <summary>
    /// Endpoints that fail on purpose, mounted after the app's own pipeline so its error handling wraps them.
    /// </summary>
    private sealed class TestEndpoints : IStartupFilter
    {
        public const string Throw = "/test/throw";
        public const string SeatsUnavailable = "/test/seats-unavailable";
        public const string SecretMessage = "connection string with a password";

        public static readonly Guid LostSeat = Guid.CreateVersion7();

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map(Throw, static branch => branch.Run(static _ => throw new InvalidOperationException(SecretMessage)));
            app.Map(SeatsUnavailable, static branch => branch.Run(static http =>
                new SeatsUnavailableError([LostSeat]).ToProblem().ExecuteAsync(http)));
        };
    }
}
