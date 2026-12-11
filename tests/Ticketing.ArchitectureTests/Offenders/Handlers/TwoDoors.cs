using Ticketing.Domain.Common;

// A deliberate violation: the rule tests show that each handler rule finds its offender.
namespace Ticketing.ArchitectureTests.Offenders.Handlers.TwoDoors;

public sealed record TwoDoorsCommand;

public sealed class TwoDoorsHandler
{
    public Task<Result<Unit>> Handle(TwoDoorsCommand command, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());

    public static Task<Result<Unit>> HandleQuietly(TwoDoorsCommand command) => Task.FromResult(Result.Ok());
}
