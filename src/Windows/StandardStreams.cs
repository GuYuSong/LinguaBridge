using System.Runtime.InteropServices;

namespace LinguaBridge;

internal static partial class StandardStreams
{
    const uint Inheritable = 1;

    /// <summary>
    /// Stops child processes from inheriting our own pipes. A caller such as Node waits until its pipes close,
    /// and a background engine holding a copy would keep it waiting for as long as the engine lives.
    /// </summary>
    internal static void KeepPrivate()
    {
        foreach (var id in (ReadOnlySpan<int>)[-10, -11, -12]) // input, output, error
        {
            var handle = GetStdHandle(id);
            if (handle is not (0 or -1)) SetHandleInformation(handle, Inheritable, 0);
        }
    }

    [DllImport("kernel32.dll")]
    static extern nint GetStdHandle(int id);

    [DllImport("kernel32.dll")]
    static extern bool SetHandleInformation(nint handle, uint mask, uint flags);
}
