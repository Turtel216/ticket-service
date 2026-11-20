using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ticketing.Infrastructure.Persistence;

namespace Ticketing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Read eagerly so a missing connection string fails at startup, not on the first request.
        var connectionString = configuration.GetConnectionString(AppDbContextOptions.ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{AppDbContextOptions.ConnectionStringName}' is not configured.");

        return services.AddDbContext<AppDbContext>(options => options.UseTicketingDatabase(connectionString));
    }
}
