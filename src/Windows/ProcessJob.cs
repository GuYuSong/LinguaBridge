using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LinguaBridge;

/// <summary>Ties a child process to this one. Windows ends it when the handle closes, even after a crash here.</summary>
internal static class ProcessJob
{
    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION on x64. Only LimitFlags is used.
    const int ExtendedLimitInformation = 9, InformationSize = 144, LimitFlagsOffset = 16;
    const int KillOnJobClose = 0x2000, SilentBreakaway = 0x1000;

    /// <param name="child">The process to end together with this one.</param>
    /// <param name="freeDescendants">Programs started by the child may outlive it.</param>
    internal static SafeFileHandle? Attach(Process child, bool freeDescendants = false)
    {
        var job = CreateJobObjectW(0, 0);
        var limits = new byte[InformationSize];
        BitConverter.TryWriteBytes(limits.AsSpan(LimitFlagsOffset), KillOnJobClose | (freeDescendants ? SilentBreakaway : 0));
        if (!job.IsInvalid && SetInformationJobObject(job, ExtendedLimitInformation, limits, limits.Length)
            && AssignProcessToJobObject(job, child.Handle)) return job;
        job.Dispose();
        return null;
    }

    internal static void End(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch { /* It ended by itself in the meantime. */ }
    }

    [DllImport("kernel32.dll")]
    static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);

    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(SafeFileHandle job, int kind, byte[] information, int size);

    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, nint process);
}
