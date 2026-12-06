using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Ticketing.Infrastructure;

namespace Ticketing.Api.Endpoints;

internal static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        // Liveness runs no checks, it answers 200f or as long as the process can serve the requests.
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = static _ => false });

        // Readiness runs the checks Infrastructure tagged, such as the PostgreSQL ping. 503 when one fails.
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = static check => check.Tags.Contains(DependencyInjection.ReadinessTag),
        });

        return app;
    }
}


