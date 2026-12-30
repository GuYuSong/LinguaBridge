namespace LinguaBridge;

/// <summary>Name, version and file layout of this installation. Everything it owns lives in one home folder.</summary>
internal static class Install
{
    internal const string Product = "LinguaBridge（译桥）";
    internal const string DefaultKeyVariable = "LINGUABRIDGE_API_KEY";

    /// <summary>The same program is installed under several names. The name decides which client it stands in for.</summary>
    internal const string CodexCommand = "LinguaBridge.exe", T3Command = "LinguaBridge.T3.exe";

    internal static readonly string Version = typeof(Install).Assembly.GetName().Version!.ToString(3);

    internal static readonly string Home = Path.TrimEndingDirectorySeparator(Path.GetFullPath(
        Environment.GetEnvironmentVariable("LINGUABRIDGE_HOME") is { Length: > 0 } custom
            ? custom
            : Path.Combine(LocalPath.LocalAppData, "LinguaBridge")));

    /// <summary>The file this process was started from.</summary>
    internal static string Program => Environment.ProcessPath!;

    internal static string Settings => Path.Combine(Home, "settings.json");
    internal static string Languages => Path.Combine(Home, "languages.json");
    internal static string Cache => Path.Combine(Home, "display");
    internal static string Originals => Path.Combine(Home, "originals");
    internal static string Models => Path.Combine(Home, "models");
    internal static string Runtime => Path.Combine(Home, "runtime");
    internal static string LlamaServer => Path.Combine(Runtime, "llama-server.exe");
    internal static string DefaultModel => Path.Combine(Runtime, "Hy-MT3-1.8B-Q8_0.gguf");
    internal static string Frontend => Path.Combine(Home, "t3-frontend");
    internal static string OrcaPlugin => Path.Combine(Home, "orca-plugin");

    internal static string InBin(string name) => Path.Combine(Home, "bin", name);

    /// <summary>
    /// True for this program under any of its names, so that it never starts itself as the native client.
    /// The first builds were called codex-bridge.exe, claude-bridge.exe and so on. Orca settings made then still use them.
    /// </summary>
    internal static bool IsBridge(string path)
    {
        var name = Path.GetFileName(path);
        return name.StartsWith("LinguaBridge.", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("-bridge.exe", StringComparison.OrdinalIgnoreCase);
    }
}
