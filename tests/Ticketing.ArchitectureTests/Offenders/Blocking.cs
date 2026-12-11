// Deliberate violations: the rule tests show that each rule finds these and passes the clean types.
namespace Ticketing.ArchitectureTests.Offenders.Blocking;

public static class ReadsTaskResult
{
    public static int Value(Task<int> task) => task.Result;
}

public static class ReadsValueTaskResult
{
    public static int Value(ValueTask<int> task) => task.Result;
}

public static class WaitsOnATask
{
    public static void Block(Task task) => task.Wait();
}

public static class WaitsOnAllTasks
{
    public static void Block(Task[] tasks) => Task.WaitAll(tasks);
}

public static class BlocksInsideAnAsyncMethod
{
    public static async Task<int> ValueAsync(Task<int> task)
    {
        await Task.Yield();
        return task.Result;
    }
}

public static class AwaitsTasks
{
    public static async Task<int> ValueAsync(Task<int> task, ValueTask<int> other) => await task + await other;
}
