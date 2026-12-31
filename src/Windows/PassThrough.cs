using System.Diagnostics;

namespace LinguaBridge;

/// <summary>Runs a native tool in place of this program, with the same arguments, input and output.</summary>
internal static class PassThrough
{
    /// <summary>Returns the exit code of the tool.</summary>
    internal static async Task<int> Run(string program, string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false }) ?? throw new BridgeError("无法启动原版编程工具");
        using var job = ProcessJob.Attach(process, freeDescendants: true);
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}
