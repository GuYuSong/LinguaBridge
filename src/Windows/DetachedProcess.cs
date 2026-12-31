using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LinguaBridge;

/// <summary>A process that does not depend on this one, and outlives it.</summary>
internal sealed class DetachedProcess : IDisposable
{
    readonly SafeFileHandle process;

    DetachedProcess(SafeFileHandle process) => this.process = process;

    internal bool HasExited => WaitForSingleObject(process, 0) == 0;

    /// <summary>It goes on running.</summary>
    public void Dispose() => process.Dispose();

    /// <summary>
    /// Process.Start would pass on every inheritable handle, not only the redirected streams. A shell that waits for
    /// its pipes to close would then wait for the helper too, so this start turns inheritance off.
    /// </summary>
    internal static DetachedProcess Start(ProcessStartInfo info)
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
        return new(new SafeFileHandle(created.Process, ownsHandle: true));
    }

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
