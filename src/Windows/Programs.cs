namespace LinguaBridge;

/// <summary>What programs are called on Windows, and where the ones we work with are installed.</summary>
internal static class Programs
{
    static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>Where this program is installed, unless LINGUABRIDGE_HOME names another folder.</summary>
    internal static string DefaultHome => Path.Combine(LocalAppData, "LinguaBridge");

    /// <summary>Only macOS has links in common places, such as /tmp.</summary>
    internal static string RealPath(string path) => path;

    /// <summary>Only on macOS is a command often a link to the program.</summary>
    internal static string? TargetOf(string _) => null;

    internal static string FileName(string program) => program + ".exe";

    /// <summary>Whether a path can belong to a program. The file need not exist.</summary>
    internal static bool IsProgramName(string path) => path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    internal static bool Exists(string path) => IsProgramName(path) && File.Exists(path);

    /// <summary>Where the installers of the chat tools put them. These folders need not be in PATH.</summary>
    internal static readonly string[] ToolFolders =
        [Path.Combine(LocalPath.Profile, ".local", "bin"), Path.Combine(LocalAppData, "agy", "bin"), Path.Combine(LocalPath.Profile, ".grok", "bin")];

    internal static readonly string[] CursorFolders = [Path.Combine(LocalAppData, "cursor-agent"), Path.Combine(LocalPath.Profile, ".local", "bin")];

    /// <summary>The command line tool of Orca.</summary>
    internal static string Orca => Path.Combine(LocalAppData, "Programs", "Orca", "resources", "bin", "orca.exe");

    /// <summary>The command line tool of DeepSeek Harness is a script inside the desktop program.</summary>
    internal static string DeepSeek => Path.Combine(LocalAppData, "Programs", "DeepSeek Harness", "DeepSeek Harness.exe");

    internal static string[] DeepSeekArguments(string program) =>
    [
        "--expose-internals", Path.Combine(Path.GetDirectoryName(program)!, "resources", "app.asar", "dsh", "node_modules",
            "@deepseek-ai", "dsh-desktop-host", "lib", "cli.js")
    ];

    /// <summary>Where Codex can be when it is not in PATH. The Codex app keeps every version in a folder of its own.</summary>
    internal static IEnumerable<string> Codex()
    {
        var versions = Path.Combine(LocalAppData, "OpenAI", "Codex", "bin");
        if (Directory.Exists(versions))
            foreach (var program in Directory.EnumerateDirectories(versions).Select(version => Path.Combine(version, "codex.exe"))
                .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc)) yield return program;
        var package = Path.Combine(AppData, "npm", "node_modules", "@openai", "codex");
        if (!Directory.Exists(package)) yield break;
        foreach (var program in Directory.EnumerateFiles(package, "codex.exe", SearchOption.AllDirectories)) yield return program;
    }
}
