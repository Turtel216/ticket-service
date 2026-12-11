namespace Ticketing.ArchitectureTests.Rules;

internal static class CodeRules
{
    /// <summary>Must not 1: business time comes from the injected <see cref="TimeProvider"/>, never the wall clock.</summary>
    public static CallsNoneOf NoWallClock { get; } = new(
        new("System.DateTime", "get_Now"),
        new("System.DateTime", "get_UtcNow"),
        new("System.DateTime", "get_Today"),
        new("System.DateTimeOffset", "get_Now"),
        new("System.DateTimeOffset", "get_UtcNow"),
        new("System.Diagnostics.Stopwatch"));

    /// <summary>
    /// Must not 7: no <c>.Result</c> or <c>.Wait()</c> on a task. The <c>GetResult</c> an <c>await</c>
    /// compiles to is on the awaiter, not the task, so awaiting stays allowed.
    /// </summary>
    public static CallsNoneOf NoBlockingWaits { get; } = new(
        new("System.Threading.Tasks.Task`1", "get_Result"),
        new("System.Threading.Tasks.ValueTask`1", "get_Result"),
        new("System.Threading.Tasks.Task", "Wait"),
        new("System.Threading.Tasks.Task", "WaitAll"),
        new("System.Threading.Tasks.Task", "WaitAny"));

    /// <summary>Must not 7: an <c>async void</c> method's exceptions crash the process instead of reaching a caller.</summary>
    public static HasNoAsyncVoidMethods NoAsyncVoid { get; } = new();

    /// <summary>Code style: <c>sealed</c> classes by default.</summary>
    public static IsSealedUnlessInherited SealedByDefault { get; } = new();

    /// <summary>Must 2: entity state changes only through domain methods, never by setting properties from outside.</summary>
    public static ExposesNoMutableState NoOutsideMutation { get; } = new();

    /// <summary>Code style: <c>record</c> types for commands, DTOs and value objects.</summary>
    public static IsARecord Record { get; } = new();
}
