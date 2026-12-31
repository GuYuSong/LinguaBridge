using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LinguaBridge;

/// <summary>
/// A process that does not depend on this one, and outlives it. T3 and Orca end a tool together with everything that belongs to
/// its session, even right after "--version". This process therefore has a session of its own from its first moment on.
/// </summary>
internal sealed class DetachedProcess : IDisposable
{
    readonly Task ending;

    DetachedProcess(int id) => ending = Task.Factory.StartNew(() => WaitFor(id), TaskCreationOptions.LongRunning);

    internal bool HasExited => ending.IsCompleted;

    /// <summary>It goes on running.</summary>
    public void Dispose() { }

    /// <summary>Process.Start would let it inherit our session, and our pipes unless they are redirected.</summary>
    internal static DetachedProcess Start(ProcessStartInfo info)
    {
        byte[] attributes = new byte[OpaqueSize], files = new byte[OpaqueSize];
        Check(posix_spawnattr_init(attributes));
        Check(posix_spawn_file_actions_init(files));
        try
        {
            Check(posix_spawnattr_setflags(attributes, OperatingSystem.IsMacOS() ? (short)(NewSession | CloseOtherFiles) : NewSessionOnLinux));
            Check(posix_spawn_file_actions_addchdir_np(files, Install.Home));
            for (var stream = 0; stream <= 2; stream++) Check(posix_spawn_file_actions_addopen(files, stream, "/dev/null", ReadAndWrite, 0));
            string?[] arguments = [info.FileName, .. info.Arguments.Split(' '), null];
            string?[] variables = [.. info.Environment.Where(pair => pair.Value != null).Select(pair => $"{pair.Key}={pair.Value}"), null];
            Check(posix_spawn(out var id, info.FileName, files, attributes, arguments, variables));
            return new(id);
        }
        finally
        {
            posix_spawn_file_actions_destroy(files);
            posix_spawnattr_destroy(attributes);
        }
    }

    static void Check(int error)
    {
        if (error != 0) throw new BridgeError($"无法启动本机翻译进程（{Marshal.GetPInvokeErrorMessage(error)}）");
    }

    /// <summary>Nobody else takes note of its end. Without that, it would stay in the list of processes for as long as this one runs.</summary>
    static void WaitFor(int id)
    {
        while (waitpid(id, out _, 0) == -1 && Marshal.GetLastPInvokeError() == Interrupted) { }
    }

    /// <summary>Enough for both opaque types. On macOS they are pointers. The tests also run on Linux, where they have some hundred bytes.</summary>
    const int OpaqueSize = 512;

    const short NewSession = 0x400, CloseOtherFiles = 0x4000, NewSessionOnLinux = 0x80;
    const int ReadAndWrite = 2, Interrupted = 4;

    [DllImport("libc")]
    static extern int posix_spawn(out int id, string path, byte[] files, byte[] attributes, string?[] arguments, string?[] environment);

    [DllImport("libc")]
    static extern int posix_spawnattr_init(byte[] attributes);

    [DllImport("libc")]
    static extern int posix_spawnattr_setflags(byte[] attributes, short flags);

    [DllImport("libc")]
    static extern int posix_spawnattr_destroy(byte[] attributes);

    [DllImport("libc")]
    static extern int posix_spawn_file_actions_init(byte[] files);

    [DllImport("libc")]
    static extern int posix_spawn_file_actions_addopen(byte[] files, int stream, string path, int flags, ushort mode);

    [DllImport("libc")]
    static extern int posix_spawn_file_actions_addchdir_np(byte[] files, string folder);

    [DllImport("libc")]
    static extern int posix_spawn_file_actions_destroy(byte[] files);

    [DllImport("libc", SetLastError = true)]
    static extern int waitpid(int id, out int status, int options);
}
