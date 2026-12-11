using Ticketing.ArchitectureTests.Rules;

namespace Ticketing.ArchitectureTests;

public sealed class MustNotTests
{
    [Theory]
    [MemberData(nameof(Layers.Names), MemberType = typeof(Layers))]
    public void Business_time_comes_from_TimeProvider(string layer) =>
        Layers.TypesOf(Layers.Named(layer)).Should()
            .MeetCustomRule(CodeRules.NoWallClock)
            .ShouldPass("Read the injected TimeProvider; never DateTime.UtcNow, DateTimeOffset.Now or Stopwatch (Must not 1).");

    [Theory]
    [MemberData(nameof(Layers.Names), MemberType = typeof(Layers))]
    public void Nothing_blocks_on_a_task(string layer) =>
        Layers.TypesOf(Layers.Named(layer)).Should()
            .MeetCustomRule(CodeRules.NoBlockingWaits)
            .ShouldPass("Await tasks; never .Result or .Wait() (Must not 7).");

    [Theory]
    [MemberData(nameof(Layers.Names), MemberType = typeof(Layers))]
    public void No_method_is_async_void(string layer) =>
        Layers.TypesOf(Layers.Named(layer)).Should()
            .MeetCustomRule(CodeRules.NoAsyncVoid)
            .ShouldPass("Return Task from async methods and lambdas; never async void (Must not 7).");
}
