using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Ticketing.Application.Abstractions;
using Ticketing.Infrastructure.Auth;
using Ticketing.Infrastructure.Background;
using Ticketing.Infrastructure.Configuration;
using Ticketing.Infrastructure.Persistence;
using Ticketing.Infrastructure.Seeding;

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

        services.TryAddSingleton(TimeProvider.System);

        // Hold duration, payment window and limit, a bad value fails at startup
        services.AddOptions<HoldOptions>()
            .BindConfiguration(HoldOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(static services => services.GetRequiredService<IOptions<HoldOptions>>().Value.ToPolicy());

        services.AddOptions<ExpiryOptions>()
            .BindConfiguration(ExpiryOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHostedService<HoldExpiryService>();

        services.AddScoped<HoldExpirySweeper>();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();

        // A missing or short signing key fails at startup
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();

        // Readiness pings PostgreSQL
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: [ReadinessTag]);

        return services;
    }

    /// <summary>
    /// Seeds the Admin from the <c>Seed</c> section at startup. Development and Docker Compose only.
    /// The API calls this in the Development environment and nowhere else.
    /// </summary>
    public static IServiceCollection AddAdminSeed(this IServiceCollection services)
    {
        services.AddOptions<SeedOptions>()
            .BindConfiguration(SeedOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services.AddHostedService<AdminSeedService>();
    }
}
