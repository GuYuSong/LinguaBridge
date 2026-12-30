using System.Diagnostics;

namespace LinguaBridge;

/// <summary>Builds child environments from system basics, so that credentials of whoever started us stay behind.</summary>
internal static class ChildEnvironment
{
    static readonly string[] Basics =
    [
        "SystemRoot", "WINDIR", "SystemDrive", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA", "USERPROFILE",
        "ProgramFiles", "ProgramFiles(x86)", "ProgramData", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS", "DOTNET_ROOT",
        "DOTNET_ROOT_X64", "COMSPEC", "VK_DRIVER_FILES", "GGML_VK_VISIBLE_DEVICES"
    ];

    /// <param name="info">The process about to be started.</param>
    /// <param name="keep">Further variables to pass on when they are set. Without PATH, only the system folders are searched.</param>
    internal static void Restrict(ProcessStartInfo info, params IEnumerable<string> keep)
    {
        foreach (var name in info.Environment.Keys.ToArray())
            if (!Basics.Contains(name, StringComparer.OrdinalIgnoreCase)) info.Environment.Remove(name);
        info.Environment["PATH"] = Environment.SystemDirectory + ";" + Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var name in keep)
            if (Environment.GetEnvironmentVariable(name) is { } value) info.Environment[name] = value;
    }
}
