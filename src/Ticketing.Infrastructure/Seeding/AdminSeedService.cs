using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Ticketing.Application.Auth.SeedAdmin;

namespace Ticketing.Infrastructure.Seeding;

/// <summary>
/// Seeds the Admin once, at startup. A failure stops the host: a development stack without its Admin,
/// or with a misconfigured one, should fail loudly rather than start half-usable.
/// </summary>
internal sealed partial class AdminSeedService(
    IServiceScopeFactory scopes, IOptions<SeedOptions> options, ILogger<AdminSeedService> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var seed = options.Value;

        var outcome = (await scope.ServiceProvider.GetRequiredService<SeedAdminHandler>()
                .Handle(new SeedAdminCommand(seed.AdminEmail, seed.AdminPassword), cancellationToken))
            .Match(
                static outcome => outcome,
                static error => throw new InvalidOperationException(
                    $"Seeding the admin from the '{SeedOptions.SectionName}' section failed: {error.Message}"));

        LogAdminSeeded(outcome);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(EventName = "AdminSeeded", Level = LogLevel.Information, Message = "Admin seed: {Outcome}")]
    private partial void LogAdminSeeded(AdminSeedOutcome outcome);
}
