namespace LinguaBridge;

/// <summary>What Windows itself provides: its variables, folders and drives.</summary>
internal static class Surroundings
{
    /// <summary>The variables that every program needs. None of them contains credentials.</summary>
    internal static readonly string[] Variables =
    [
        "SystemRoot", "WINDIR", "SystemDrive", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA", "USERPROFILE",
        "ProgramFiles", "ProgramFiles(x86)", "ProgramData", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS", "DOTNET_ROOT",
        "DOTNET_ROOT_X64", "COMSPEC", "VK_DRIVER_FILES", "GGML_VK_VISIBLE_DEVICES"
    ];

    /// <summary>PATH with nothing but the folders of Windows.</summary>
    internal static string SystemPath => Environment.SystemDirectory + ";" + Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>A variable that the user has set permanently. Orca starts its plugins without most of them, so it is also read from the settings of Windows.</summary>
    internal static string? Variable(string name) =>
        new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine }
            .Select(target => Environment.GetEnvironmentVariable(name, target)).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    /// <summary>Whether a path lies on a drive of this computer, where looking at files is fast.</summary>
    internal static bool IsOnFixedDrive(string path) => new DriveInfo(path[..1]).DriveType == DriveType.Fixed;
}
