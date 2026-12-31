namespace LinguaBridge;

/// <summary>
/// A name that a process owns until it ends, so that all others of this account can see that it is running. On macOS it is a
/// locked file, which the system unlocks even after a crash. The named mutexes of .NET lie in /tmp, where macOS removes what
/// was not used for some days, and Local\ would mean one terminal there.
/// </summary>
internal sealed class Gate : IDisposable
{
    /// <summary>Longer paths cannot belong to a socket.</summary>
    const int MaxSocketPath = 103;

    readonly FileStream? file;

    static string Folder => Path.Combine(Install.Home, "run");

    /// <summary>False if another process already has the name.</summary>
    internal bool IsMine => file != null;

    /// <param name="name">Without a slash.</param>
    internal Gate(string name)
    {
        CreateFolder();
        // Somebody who looks at the gate at this moment locks it too, but only for an instant.
        for (var attempt = 0; file == null && attempt < 6; attempt++)
        {
            if (attempt > 0) Thread.Sleep(5);
            // With these options, .NET makes sure that it has not locked a file that its last owner was just deleting.
            try { file = new(Path.Combine(Folder, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
            catch (IOException) { /* See above, or it is taken. */ }
        }
    }

    internal static bool IsTaken(string name)
    {
        try
        {
            using var look = new FileStream(Path.Combine(Folder, name), FileMode.Open, FileAccess.Read, FileShare.Read, 1);
            return false;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return false; }
        catch (IOException) { return true; }
    }

    public void Dispose() => file?.Dispose();

    /// <summary>Waits until no other process does the same thing. Null if that takes too long.</summary>
    internal static IDisposable? Wait(string name, int milliseconds)
    {
        for (var end = Environment.TickCount64 + milliseconds; ; Thread.Sleep(10))
        {
            var turn = new Gate(name);
            if (turn.IsMine) return turn;
            if (Environment.TickCount64 >= end) return null;
        }
    }

    /// <summary>
    /// The pipe that a process with this name listens to. .NET would put it into the folder for temporary files, whose path is
    /// too long for that on macOS, and need not be the same for T3, Orca and a terminal.
    /// </summary>
    internal static string PipeOf(string name)
    {
        CreateFolder();
        var path = Path.Combine(Folder, Fingerprint.OfText(name));
        return TextFile.Utf8.GetByteCount(path) <= MaxSocketPath ? path : "/tmp/LinguaBridge-" + Fingerprint.OfText(path);
    }

    static void CreateFolder() => Directory.CreateDirectory(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}
