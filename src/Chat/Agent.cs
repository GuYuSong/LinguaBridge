namespace LinguaBridge;

/// <summary>
/// A chat tool besides Codex that Orca can start through us. Orca chooses it by the name of our program,
/// and owns its sign-in, permissions and working directory.
/// </summary>
/// <param name="Id">The key in the settings.</param>
/// <param name="Label">The name shown to the user.</param>
/// <param name="Program">The file name of the original program.</param>
/// <param name="Command">Our program under the name that stands for this tool.</param>
internal sealed record Agent(string Id, string Label, string Program, string Command)
{
    internal const string CodexId = "codex";

    static readonly Agent[] All =
    [
        new("claude", "Claude", "claude.exe", "LinguaBridge.Claude.exe"),
        new("cage", "Cage", "claude-cage.exe", "LinguaBridge.Cage.exe"),
        new("antigravity", "Antigravity", "agy.exe", "LinguaBridge.Antigravity.exe"),
        new("grok", "Grok Build", "grok.exe", "LinguaBridge.Grok.exe")
    ];

    internal sealed record Info(string Id, string Label, string Command, bool Available);

    /// <summary>The tool this process stands in for, or null for Codex. The first builds were called claude-bridge.exe and so on.</summary>
    internal static Agent? Current => All.FirstOrDefault(agent =>
        LocalPath.IsNamed(Install.Program, agent.Command) || LocalPath.IsNamed(Install.Program, agent.Id + "-bridge.exe"));

    /// <summary>All tools including Codex, with the command to enter in Orca.</summary>
    internal static List<Info> List(Options options) =>
    [
        new(CodexId, "Codex / ChatGPT", Install.InBin(Install.CodexCommand), CodexClient.TryFind(options.CodexPath) != null),
        .. All.Select(agent => new Info(agent.Id, agent.Label, Install.InBin(agent.Command), agent.TryFindProgram(options) != null))
    ];

    /// <summary>Whether the path may be stored as the original program of a tool.</summary>
    internal static bool Accepts(string id, string? path) =>
        All.FirstOrDefault(agent => agent.Id == id) is { } agent && LocalPath.IsLocal(path)
        && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Install.IsBridge(path)
        && !LocalPath.Same(Path.GetFullPath(path), Install.Program)
        && (id != "cage" || LocalPath.IsNamed(path, agent.Program));

    /// <summary>Stores which program a tool's command starts. An empty path goes back to finding it automatically.</summary>
    internal static Options SetProgram(Options options, string id, string path)
    {
        var updated = options with { AgentPaths = new(options.AgentPaths) };
        if (id == CodexId)
        {
            if (path != "") CodexClient.Find(path);
            updated = updated with { CodexPath = path };
        }
        else if (path == "") updated.AgentPaths.Remove(id);
        else if (Accepts(id, path) && File.Exists(path)) updated.AgentPaths[id] = path;
        else throw new BridgeError(id == "cage" ? "Cage 必须指向 claude-cage.exe" : "请选择原版程序的 EXE 文件");
        SettingsStore.Replace(options, updated);
        return updated;
    }

    internal string FindProgram(Options options)
    {
        if (options.AgentPaths.TryGetValue(Id, out var configured))
            return Accepts(Id, configured) && File.Exists(configured)
                ? configured
                : throw new BridgeError($"找不到已选择的 {Label} 启动程序，请检查 agentPaths");
        if (Id == "cage")
        {
            // Cage keeps its sign-in apart from Claude's, so there is no second place to look.
            var cage = Path.Combine(T3Settings.Root, "providers", "cage", Program);
            return Accepts(Id, cage) && File.Exists(cage) ? cage : throw new BridgeError("未找到 Cage 自己的 claude-cage.exe，不会回退到本机 Claude");
        }
        return LocalPath.SearchFolders(Path.Combine(LocalPath.Profile, ".local", "bin"),
                Path.Combine(LocalPath.LocalAppData, "agy", "bin"), Path.Combine(LocalPath.Profile, ".grok", "bin"))
            .Select(folder => Path.Combine(folder, Program)).FirstOrDefault(path => Accepts(Id, path) && File.Exists(path))
            ?? throw new BridgeError($"未找到 {Program}，请在「管理翻译」按 A 选择原始命令");
    }

    string? TryFindProgram(Options options)
    {
        try { return FindProgram(options); }
        catch (BridgeError) { return null; }
    }

    /// <summary>Whether these arguments start a chat connection. Anything else, such as signing in, is none of our business.</summary>
    internal bool IsChat(string[] arguments)
    {
        if (arguments.Any(argument => argument is "--help" or "-h" or "--version" or "-v")) return false;
        return Id switch
        {
            "antigravity" => arguments.Contains("acp"),
            "grok" => arguments.Contains("agent") && arguments.Contains("stdio"),
            _ => IsStreamJson("--input-format") && IsStreamJson("--output-format")
        };

        bool IsStreamJson(string option) => arguments.Contains(option + "=stream-json")
            || arguments.Zip(arguments.Skip(1)).FirstOrDefault(pair => pair.First == option).Second == "stream-json";
    }
}
