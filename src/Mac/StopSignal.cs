using System.IO.Pipes;

namespace LinguaBridge;

/// <summary>Asks the process that owns a <see cref="Gate"/> to end. On macOS it listens to a pipe, and any visitor is the signal.</summary>
internal static class StopSignal
{
    static string PipeOf(string gate) => Gate.PipeOf(gate + "-stop");

    /// <summary>Returns false if there is no such process.</summary>
    internal static bool Send(string gate)
    {
        if (!Gate.IsTaken(gate)) return false;
        using var visit = new NamedPipeClientStream(".", PipeOf(gate), PipeDirection.Out, PipeOptions.CurrentUserOnly);
        try { visit.Connect(2000); }
        catch (TimeoutException) { return false; }
        return true;
    }

    /// <summary>Waits for the signal until the result is disposed.</summary>
    internal static IDisposable Listen(string gate, Action stop)
    {
        var pipe = new NamedPipeServerStream(PipeOf(gate), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        pipe.WaitForConnectionAsync().ContinueWith(_ => stop(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        return pipe;
    }
}
