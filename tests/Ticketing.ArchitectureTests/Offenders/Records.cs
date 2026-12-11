// Deliberate violations: the rule tests show that each rule finds these and passes the clean types.
namespace Ticketing.ArchitectureTests.Offenders.Records;

public sealed class ClassCommand
{
    public int Value { get; init; }
}

public sealed record RecordCommand(int Value);
