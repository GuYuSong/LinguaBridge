using System.Diagnostics;
using System.Text;

namespace LinguaBridge;

/// <summary>Runs a command line tool that is a part of macOS.</summary>
internal static class SystemTool
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    /// <summary>Returns the exit code of the tool and what it has printed.</summary>
    /// <param name="limit">After this time the tool is ended. Without a limit, it may wait for the user.</param>
    internal static (int Code, string Output) Run(string program, string[] arguments, string input = "", TimeSpan? limit = null)
    {
        var info = new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = TextFile.Utf8, StandardOutputEncoding = TextFile.Utf8, StandardErrorEncoding = TextFile.Utf8
        };
        info.Environment["LC_ALL"] = "en_US.UTF-8"; // Without a terminal, nothing else tells them that this text is UTF-8.
        using var process = Process.Start(info)!;
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        var output = new StringBuilder();
        var reading = Read(process.StandardOutput, output);
        try
        {
            process.StandardInput.Write(input);
            process.StandardInput.Close();
        }
        catch (IOException) { /* It does not read its input. */ }
        if (!process.WaitForExit(limit ?? Timeout.InfiniteTimeSpan))
        {
            ProcessJob.End(process);
            throw new TimeoutException();
        }
        reading.Wait(Patience); // Something it has started can keep the pipe open.
        lock (output) return (process.ExitCode, output.ToString());
    }

    static async Task Read(StreamReader reader, StringBuilder output)
    {
        var buffer = new char[4096];
        while (await reader.ReadAsync(buffer) is var count and > 0)
            lock (output) output.Append(buffer, 0, count);
    }
}
