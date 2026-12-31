using System.Diagnostics;

namespace LinguaBridge;

/// <summary>
/// Starts this program again as a long-running helper: the model engine or the T3 service.
/// Each helper owns a <see cref="Gate"/> for as long as it runs.
/// </summary>
internal static class BackgroundService
{
    static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(5.5);
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(45);

    /// <summary>
    /// Waits until the helper is ready and starts it if needed. Several chats, T3 and Orca can ask at the same moment.
    /// One of them starts the helper, all of them wait for its own sign of readiness.
    /// </summary>
    internal static async Task<bool> Ensure(string gate, Func<bool> isReady, Func<ProcessStartInfo> describe)
    {
        if (isReady()) return true;
        using var election = new Gate(gate + "-starting");
        var clock = Stopwatch.StartNew();
        // A previous helper may be about to exit: no longer ready, but still holding its gate.
        while (election.IsMine && Gate.IsTaken(gate))
        {
            if (isReady()) return true;
            if (clock.Elapsed >= StartLimit) return false;
            await Task.Delay(PollInterval);
        }
        if (isReady()) return true;
        using var child = election.IsMine ? DetachedProcess.Start(describe()) : null;
        while (!isReady())
        {
            var hasFailed = child is { HasExited: true } && !Gate.IsTaken(gate);
            if (hasFailed || clock.Elapsed >= StartLimit) return isReady();
            await Task.Delay(PollInterval);
        }
        return true;
    }
}
