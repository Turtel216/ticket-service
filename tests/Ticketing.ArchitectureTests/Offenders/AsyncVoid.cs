// Deliberate violations: the rule tests show that each rule finds these and passes the clean types.
namespace Ticketing.ArchitectureTests.Offenders.AsyncVoid;

public static class HasAnAsyncVoidMethod
{
    public static async void FireAndForget() => await Task.Yield();
}

public static class HasAnAsyncVoidLambda
{
    public static Action FireAndForget() => static async () => await Task.Yield();
}

public static class HasAnAsyncTaskMethod
{
    public static async Task RunAsync() => await Task.Yield();
}
