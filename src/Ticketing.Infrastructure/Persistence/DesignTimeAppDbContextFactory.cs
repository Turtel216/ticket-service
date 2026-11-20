using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ticketing.Infrastructure.Persistence;

/// <summary>
/// Lets dotnet-ef build the context without booting the API host, so migrations and the
/// migrations bundle never depend on API settings such as JWT keys. A bundle run overrides
/// the connection string with <c>--connection</c>.
/// </summary>
public sealed class DesignTimeAppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    private const string LocalConnectionString =
        "Host=localhost;Database=ticketing;Username=ticketing;Password=ticketing";

    public AppDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseTicketingDatabase(
                Environment.GetEnvironmentVariable($"ConnectionStrings__{AppDbContextOptions.ConnectionStringName}")
                ?? LocalConnectionString)
            .Options);
}
