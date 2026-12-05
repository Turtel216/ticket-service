using Microsoft.EntityFrameworkCore;

namespace Ticketing.Infrastructure.Persistence;

/// <summary>
/// The single place that decides how <see cref="AppDbContext"/> talks to PostgreSQL,
/// shared by the runtime registration and the design-time factory used by dotnet-ef.
/// </summary>
public static class AppDbContextOptions
{
    public const string ConnectionStringName = "Db";

    public static TBuilder UseTicketingDatabase<TBuilder>(this TBuilder options, string connectionString)
        where TBuilder : DbContextOptionsBuilder
    {
        options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
        return options;
    }
}
