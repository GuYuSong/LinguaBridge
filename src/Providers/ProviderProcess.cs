using System.Diagnostics;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LinguaBridge;

/// <summary>A running client of a provider. Text travels through its pipes, never on the command line.</summary>
internal sealed class ProviderProcess : IDisposable
{
    internal const int MaxOutput = 8 * 1024 * 1024;
    static readonly TimeSpan EndLimit = TimeSpan.FromMilliseconds(600);

    /// <summary>What a client needs from the environment besides the basics. Credentials in other variables stay behind.</summary>
    internal static readonly string[] SessionVariables =
        ["PATH", "HOME", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "USERDOMAIN", "USERNAME", "PATHEXT"];

    readonly Process process;
    readonly SafeFileHandle? job;
    readonly bool ownsFolder;

    /// <summary>Where it runs. Without a folder in the command, that is an empty one, so that it finds no project, instructions or files.</summary>
    internal string Folder { get; }

    /// <param name="command">The client to start.</param>
    /// <param name="freeDescendants">Programs started by the client may outlive it.</param>
    internal ProviderProcess(ProcessStartInfo command, bool freeDescendants = false)
    {
        ownsFolder = command.WorkingDirectory == "";
        if (ownsFolder) command.WorkingDirectory = Directory.CreateTempSubdirectory("LinguaBridge-Translate-").FullName;
        Folder = command.WorkingDirectory;
        try { process = Process.Start(command) ?? throw new BridgeError("无法启动翻译客户端"); }
        catch
        {
            RemoveFolder();
            throw;
        }
        job = ProcessJob.Attach(process, freeDescendants);
        process.StandardInput.NewLine = "\n";
        // Error output can contain account details, so it is read but not kept.
        _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
    }

    internal StreamWriter Input => process.StandardInput;
    internal StreamReader Output => process.StandardOutput;
    internal bool HasExited => process.HasExited;

    internal static ProcessStartInfo Command(string program, IEnumerable<string> arguments, string? folder = null)
    {
        var info = new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder ?? "",
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = TextFile.Utf8, StandardOutputEncoding = TextFile.Utf8, StandardErrorEncoding = TextFile.Utf8
        };
        ChildEnvironment.Restrict(info, SessionVariables);
        return info;
    }

    /// <summary>Hands over the input, waits for the end of the program and returns what it printed.</summary>
    internal static async Task<string> Run(ProcessStartInfo command, string input, string failure, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        using var running = new ProviderProcess(command);
        using var stop = cancel.Register(running.Kill);
        var reading = running.ReadAll(cancel);
        await running.Input.WriteAsync(input.AsMemory(), cancel);
        running.Input.Close();
        var output = await reading;
        await running.process.WaitForExitAsync(cancel);
        return running.process.ExitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output.Trim() : throw new BridgeError(failure);
    }

    async Task<string> ReadAll(CancellationToken cancel)
    {
        var output = new StringBuilder();
        var buffer = new char[8192];
        while (await Output.ReadAsync(buffer, cancel) is var count and > 0)
        {
            if (output.Length + count > MaxOutput) throw new BridgeError("供应商输出过长");
            output.Append(buffer, 0, count);
        }
        return output.ToString();
    }

    internal void Kill() => ProcessJob.End(process);

    /// <summary>Closes its input, which asks a client to end, and does not wait long for that.</summary>
    public void Dispose()
    {
        try
        {
            process.StandardInput.Close();
            process.WaitForExit(EndLimit);
        }
        catch { /* It has ended already, or does not read any more. */ }
        Kill();
        job?.Dispose();
        process.Dispose();
        RemoveFolder();
    }

    /// <summary>Only removes an empty folder. If the client has left something in it, that is not ours to delete.</summary>
    void RemoveFolder()
    {
        if (!ownsFolder) return;
        try { Directory.Delete(Folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
