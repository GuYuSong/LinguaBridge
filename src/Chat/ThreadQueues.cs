namespace LinguaBridge;

/// <summary>
/// Runs the work of one chat thread strictly in order, and that of different threads side by side, so that
/// a slow translation in one chat never holds up another.
/// </summary>
internal sealed class ThreadQueues
{
    const int MaxWaiting = 1024, MaxIdleThreads = 64;

    readonly Dictionary<string, Task> last = [];
    readonly SemaphoreSlim slots = new(MaxWaiting);

    internal bool IsBusy => slots.CurrentCount < MaxWaiting;

    /// <summary>Only called by the one task that reads the connection.</summary>
    internal async Task Add(string thread, Func<Task> work)
    {
        await slots.WaitAsync();
        if (last.Count >= MaxIdleThreads)
            foreach (var idle in last.Where(entry => entry.Value.IsCompletedSuccessfully).Select(entry => entry.Key).ToList()) last.Remove(idle);
        var previous = last.GetValueOrDefault(thread, Task.CompletedTask);
        last[thread] = Task.Run(async () =>
        {
            try
            {
                await previous;
                await work();
            }
            finally { slots.Release(); }
        });
    }

    internal Task Finish() => Task.WhenAll(last.Values);
}
