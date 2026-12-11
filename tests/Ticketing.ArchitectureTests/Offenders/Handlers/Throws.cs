using Ticketing.Domain.Common;

// A deliberate violation: the rule tests show that each handler rule finds its offender.
namespace Ticketing.ArchitectureTests.Offenders.Handlers.Throws;

public sealed record ThrowsCommand;

public sealed class ThrowsHandler
{
    public Task<Unit> Handle(ThrowsCommand command, CancellationToken cancellationToken) => Task.FromResult(Unit.Value);
}
