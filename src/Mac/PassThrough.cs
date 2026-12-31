using System.Collections;
using System.Runtime.InteropServices;

namespace LinguaBridge;

/// <summary>
/// Runs a native tool in place of this program, with the same arguments, input and output. On macOS the tool replaces this process,
/// so that signals, the terminal and the exit code are its own from here on.
/// </summary>
internal static class PassThrough
{
    /// <summary>Only returns, with an error, if the tool cannot be started.</summary>
    internal static Task<int> Run(string program, string[] arguments)
    {
        RemoveOwnSockets();
        // .NET ignores this signal, and the tool would inherit that. All others are reset by the system.
        signal(BrokenPipe, handler: 0);
        string?[] variables = [.. from DictionaryEntry pair in Environment.GetEnvironmentVariables() select $"{pair.Key}={pair.Value}", null];
        execve(program, [program, .. arguments, null], variables);
        throw new BridgeError($"无法启动原版编程工具（{Marshal.GetLastPInvokeErrorMessage()}）");
    }

    /// <summary>.NET listens for debuggers in the folder for temporary files, and would only clean that up at the end of this process.</summary>
    static void RemoveOwnSockets()
    {
        try
        {
            foreach (var name in (string[])["dotnet-diagnostic", "clr-debug-pipe"])
                foreach (var file in Directory.EnumerateFiles(Path.GetTempPath(), $"{name}-{Environment.ProcessId}-*")) File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* They are only in the way. */ }
    }

    const int BrokenPipe = 13;

    [DllImport("libc", SetLastError = true)]
    static extern int execve(string path, string?[] arguments, string?[] environment);

    [DllImport("libc")]
    static extern nint signal(int number, nint handler);
}
