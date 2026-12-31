namespace LinguaBridge;

/// <summary>
/// A name that a process owns until it ends, so that all others of this account can see that it is running. On Windows it is
/// a mutex that nobody ever locks.
/// </summary>
internal sealed class Gate : IDisposable
{
    const string Prefix = @"Local\";

    readonly Mutex mutex;

    /// <summary>False if another process already has the name.</summary>
    internal bool IsMine { get; }

    /// <param name="name">Without a backslash.</param>
    internal Gate(string name)
    {
        mutex = new(false, Prefix + name, out var isFirst);
        // Somebody who looks at the gate at this moment keeps the name alive, but only for an instant.
        for (var attempt = 1; !isFirst && attempt < 6; attempt++)
        {
            mutex.Dispose();
            Thread.Sleep(5);
            mutex = new(false, Prefix + name, out isFirst);
        }
        IsMine = isFirst;
    }

    internal static bool IsTaken(string name)
    {
        if (!Mutex.TryOpenExisting(Prefix + name, out var handle)) return false;
        handle.Dispose();
        return true;
    }

    public void Dispose() => mutex.Dispose();

    /// <summary>Waits until no other process does the same thing. Null if that takes too long.</summary>
    internal static IDisposable? Wait(string name, int milliseconds)
    {
        var turn = new Mutex(false, Prefix + name);
        try
        {
            if (turn.WaitOne(milliseconds)) return new Turn(turn);
            turn.Dispose();
            return null;
        }
        catch (AbandonedMutexException) { return new Turn(turn); } // The other process has crashed. Its files are still complete.
    }

    sealed class Turn(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    /// <summary>The pipe that a process with this name listens to.</summary>
    internal static string PipeOf(string name) => name;
}
