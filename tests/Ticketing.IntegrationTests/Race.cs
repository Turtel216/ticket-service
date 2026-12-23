namespace Ticketing.IntegrationTests;

/// <summary>Runs work in parallel from one start gate, so the contenders really meet.</summary>
internal static class Race
{
    /// <summary>
    /// Lines every contender up behind the gate, opens it and returns what each one got, in the order given.
    /// </summary>
    public static async Task<IReadOnlyList<T>> RunAsync<T>(params IEnumerable<Func<Task<T>>> contenders)
    {
        // Without this option the contenders would start one after another, on the thread that opens the gate.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = contenders.Select(contender => RunAfterAsync(gate.Task, contender)).ToList();
        gate.SetResult();
        return await Task.WhenAll(running);
    }

    private static async Task<T> RunAfterAsync<T>(Task gate, Func<Task<T>> contender)
    {
        await gate;
        return await contender();
    }
}
