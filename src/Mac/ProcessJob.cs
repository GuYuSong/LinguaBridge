using System.Diagnostics;

namespace LinguaBridge;

/// <summary>
/// Ties a child process to this one. macOS has nothing like the job objects of Windows, so a small shell waits beside the child.
/// It reads from a pipe that only this process holds, and the system closes that pipe even after a crash here.
/// </summary>
internal static class ProcessJob
{
    /// <summary>A line means that the child has been taken care of. Without one, it gets a moment to clean up before it is killed.</summary>
    const string Guard = """
        exec >/dev/null 2>&1
        read -r _ && exit
        [ "$2" = all ] && below=$(pgrep -P "$1")
        kill "$1" $below
        for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do
          sleep 0.1
          kill -0 "$1" || break
        done
        kill -9 "$1" $below
        """;

    /// <param name="child">The process to end together with this one.</param>
    /// <param name="freeDescendants">Programs started by the child may outlive it.</param>
    internal static IDisposable? Attach(Process child, bool freeDescendants = false)
    {
        var info = new ProcessStartInfo("/bin/sh", ["-c", Guard, "LinguaBridge", child.Id.ToString(), freeDescendants ? "one" : "all"])
        {
            UseShellExecute = false, RedirectStandardInput = true
        };
        info.Environment["PATH"] = Surroundings.SystemPath;
        return Process.Start(info) is { } guard ? new Attachment(guard) : null;
    }

    sealed class Attachment(Process guard) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                guard.StandardInput.Write('\n');
                guard.StandardInput.Close();
            }
            catch (IOException) { /* It has been ended together with the child. */ }
            guard.Dispose();
        }
    }

    internal static void End(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch { /* It ended by itself in the meantime. */ }
    }
}
