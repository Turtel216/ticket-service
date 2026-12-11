using Ticketing.Domain.Common;

// A deliberate violation: the rule tests show that each handler rule finds its offender.
namespace Ticketing.ArchitectureTests.Offenders.Handlers.Misfiled;

public sealed record MisfiledQuery;

public sealed class SomewhereElseHandler
{
    public Task<Result<Unit>> Handle(MisfiledQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
