// Deliberate violations: the rule tests show that each rule finds these and passes the clean types.
namespace Ticketing.ArchitectureTests.Offenders.MutableState;

public sealed class HasAPublicSetter
{
    public int Count { get; set; }
}

public sealed class HasAPublicField
{
    public int Count;
}

public sealed class ChangesOnlyThroughMethods
{
    public const int Limit = 10;

    public static readonly int Start = 1;

    public int Count { get; private set; }

    public void Increment() => Count = Math.Min(Count + 1, Limit);
}

public sealed record HasInitOnlyProperties(int Count);

public enum Colour
{
    Red,
}
