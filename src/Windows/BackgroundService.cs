using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LinguaBridge;

/// <summary>
/// Starts this program again as a long-running helper: the model engine or the T3 service.
/// Each helper owns a named mutex, its gate, for as long as it runs.
/// </summary>
internal static class BackgroundService
{
    static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(5.5);
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(45);

    internal static bool IsRunning(string gate)
    {
        if (!Mutex.TryOpenExisting(gate, out var handle)) return false;
        handle.Dispose();
        return true;
    }

    /// <summary>
    /// Waits until the helper is ready and starts it if needed. Several chats, T3 and Orca can ask at the same moment.
    /// One of them starts the helper, all of them wait for its own sign of readiness.
    /// </summary>
    internal static async Task<bool> Ensure(string gate, Func<bool> isReady, Func<ProcessStartInfo> describe)
    {
        if (isReady()) return true;
        using var election = new Mutex(false, gate + "-starting", out var isStarter);
        var clock = Stopwatch.StartNew();
        // A previous helper may be about to exit: no longer ready, but still holding its gate.
        while (isStarter && IsRunning(gate))
        {
            if (isReady()) return true;
            if (clock.Elapsed >= StartLimit) return false;
            await Task.Delay(PollInterval);
        }
        if (isReady()) return true;
        using var child = isStarter ? Start(describe()) : null;
        while (!isReady())
        {
            var hasFailed = child != null && HasExited(child) && !IsRunning(gate);
            if (hasFailed || clock.Elapsed >= StartLimit) return isReady();
            await Task.Delay(PollInterval);
        }
        return true;
    }

    /// <summary>
    /// Process.Start would pass on every inheritable handle, not only the redirected streams. A shell that waits for
    /// its pipes to close would then wait for the helper too, so this start turns inheritance off.
    /// </summary>
    static SafeFileHandle Start(ProcessStartInfo info)
    {
        var environment = new StringBuilder();
        foreach (var (name, value) in info.Environment.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            if (name.Length > 0 && value != null) environment.Append(name).Append('=').Append(value).Append('\0');
        environment.Append('\0');

        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
        if (!CreateProcessW(info.FileName, new StringBuilder($"\"{info.FileName}\" {info.Arguments}"), 0, 0, inheritHandles: false,
                NoWindow | UnicodeEnvironment, environment.ToString(), Install.Home, ref startup, out var created))
            throw new BridgeError($"无法启动本机翻译进程（Windows {Marshal.GetLastWin32Error()}）");
        using var thread = new SafeFileHandle(created.Thread, ownsHandle: true);
        return new SafeFileHandle(created.Process, ownsHandle: true);
    }

    static bool HasExited(SafeFileHandle process) => WaitForSingleObject(process, 0) == 0;

    const uint NoWindow = 0x08000000, UnicodeEnvironment = 0x400;

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public uint X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
        public ushort Show, ReservedSize;
        public nint ReservedData, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo
    {
        public nint Process, Thread;
        public uint ProcessId, ThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessW(string application, StringBuilder command, nint processAttributes, nint threadAttributes,
        bool inheritHandles, uint flags, string environment, string directory, ref StartupInfo startup, out ProcessInfo created);

    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);
}
