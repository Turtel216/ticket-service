using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ticketing.Application.Abstractions;
using Ticketing.Infrastructure.Auth;
using Ticketing.Infrastructure.Persistence;

namespace Ticketing.Infrastructure;

public static class DependencyInjection
{

    /// <summary>
    /// Tag of the health checks that must pass before the API takes traffic. The API maps them
    /// to <c>/health/ready</c> without knowing what they check.
    /// </summary>
    public const string ReadinessTag = "ready";
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Read eagerly so a missing connection string fails at startup, not on the first request.
        var connectionString = configuration.GetConnectionString(AppDbContextOptions.ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{AppDbContextOptions.ConnectionStringName}' is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseTicketingDatabase(connectionString));
        services.AddScoped<IAppDbContext>(static services => services.GetRequiredService<AppDbContext>());

        services.AddSingleton<IPasswordHasher, PasswordHasher>();

        // Readiness pings PostgreSQL
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: [ReadinessTag]);

        return services;
    }
}
