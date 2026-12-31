namespace LinguaBridge;

/// <summary>Asks the process that owns a <see cref="Gate"/> to end.</summary>
internal static class StopSignal
{
    static string NameOf(string gate) => $@"Local\{gate}-stop";

    /// <summary>Returns false if there is no such process.</summary>
    internal static bool Send(string gate)
    {
        if (!EventWaitHandle.TryOpenExisting(NameOf(gate), out var signal)) return false;
        using (signal) signal.Set();
        return true;
    }

    /// <summary>Waits for the signal until the result is disposed.</summary>
    internal static IDisposable Listen(string gate, Action stop) => new Listener(gate, stop);

    sealed class Listener : IDisposable
    {
        readonly EventWaitHandle signal;
        readonly RegisteredWaitHandle waiting;

        internal Listener(string gate, Action stop)
        {
            signal = new(false, EventResetMode.ManualReset, NameOf(gate));
            waiting = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => stop(), null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public void Dispose()
        {
            waiting.Unregister(null);
            signal.Dispose();
        }
    }
}
