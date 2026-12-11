using Ticketing.Domain.Common;

// A deliberate violation: the rule tests show that each handler rule finds its offender.
namespace Ticketing.ArchitectureTests.Offenders.Handlers.NoToken;

public sealed record NoTokenCommand;

public sealed class NoTokenHandler
{
    public Task<Result<Unit>> Handle(NoTokenCommand command) => Task.FromResult(Result.Ok());
}
