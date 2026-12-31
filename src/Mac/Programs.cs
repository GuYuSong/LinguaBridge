using System.Runtime.InteropServices;

namespace LinguaBridge;

/// <summary>What programs are called on macOS, and where the ones we work with are installed.</summary>
internal static class Programs
{
    const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>
    /// Where this program is installed, unless LINGUABRIDGE_HOME names another folder. It has no space in it like the usual
    /// "Application Support", because Orca takes the command of a tool apart at every space.
    /// </summary>
    internal static string DefaultHome => Path.Combine(LocalPath.Profile, ".linguabridge");

    /// <summary>The program a link leads to in the end. Null if it is no link, or if there is no such file.</summary>
    internal static string? TargetOf(string path)
    {
        try { return File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static string FileName(string program) => program;

    /// <summary>Whether a path can belong to a program. The file need not exist.</summary>
    internal static bool IsProgramName(string path) => !Path.EndsInDirectorySeparator(path);

    internal static bool Exists(string path) => File.Exists(path) && (File.GetUnixFileMode(path) & AnyExecute) != 0;

    internal static readonly string[] ApplicationFolders = ["/Applications", Path.Combine(LocalPath.Profile, "Applications")];

    /// <summary>Where the installers of the chat tools, Homebrew and npm put them. A program that no terminal has started need not have these folders in PATH.</summary>
    internal static readonly string[] ToolFolders =
    [
        Path.Combine(LocalPath.Profile, ".local", "bin"), "/opt/homebrew/bin", "/usr/local/bin",
        Path.Combine(LocalPath.Profile, ".gemini", "bin"), Path.Combine(LocalPath.Profile, ".grok", "bin")
    ];

    internal static string[] CursorFolders => ToolFolders;

    /// <summary>The command line tool of Orca.</summary>
    internal static string Orca => InApplication("Orca.app", "bin", "orca");

    /// <summary>The command line tool of DeepSeek Harness.</summary>
    internal static string DeepSeek => InApplication("DeepSeek Harness.app", "runtime", "cli", "bin", "dsh");

    internal static string[] DeepSeekArguments(string _) => [];

    /// <summary>Where Codex can be when it is not in PATH. The desktop programs of OpenAI contain it too.</summary>
    internal static IEnumerable<string> Codex() => ToolFolders.Concat(
            from application in (string[])["ChatGPT.app", "Codex.app"]
            from folder in ApplicationFolders
            from place in (string[])["Contents/Resources/codex-cli/bin", "Contents/Resources"]
            select Path.Combine(folder, application, place))
        .Select(folder => Path.Combine(folder, "codex"));

    static string InApplication(string application, params string[] resource)
    {
        var places = ApplicationFolders.Select(folder => Path.Combine([folder, application, "Contents", "Resources", .. resource])).ToList();
        return places.Find(File.Exists) ?? places[0];
    }

    /// <summary>
    /// The path without any links in it, of a folder that need not exist yet. T3 and the system name our folder and program like
    /// this, and we compare them with our own paths.
    /// </summary>
    internal static string RealPath(string path)
    {
        var resolved = new byte[4096];
        if (realpath(path, resolved) != 0) return TextFile.Utf8.GetString(resolved, 0, Array.IndexOf(resolved, (byte)0));
        return Path.GetDirectoryName(path) is { } parent ? Path.Combine(RealPath(parent), Path.GetFileName(path)) : path;
    }

    [DllImport("libc")]
    static extern nint realpath(string path, byte[] resolved);
}
