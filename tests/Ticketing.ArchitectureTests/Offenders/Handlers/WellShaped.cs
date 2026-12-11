using Ticketing.Domain.Common;

// The well-shaped handler every handler rule passes.
namespace Ticketing.ArchitectureTests.Offenders.Handlers.WellShaped;

public sealed record WellShapedCommand;

public sealed class WellShapedHandler
{
    public Task<Result<Unit>> Handle(WellShapedCommand command, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
