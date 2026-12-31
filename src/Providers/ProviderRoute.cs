using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>Which of a provider's clients can be run on its own, and how to talk to it.</summary>
internal enum ClientKind { Codex, Claude, Cage, Antigravity, Grok, Cursor, Pi, DeepSeek }

/// <summary>
/// The program and account behind a chosen provider model. It is always looked up in the settings of T3 or Orca, or on this
/// computer, never taken from a message, and an instance whose sign-in cannot be used safely is refused.
/// </summary>
/// <param name="Client">The client to run.</param>
/// <param name="Program">Its executable.</param>
/// <param name="AccountFolder">The instance's own configuration folder, if it has one.</param>
/// <param name="WorkFolder">A folder the client insists on. Otherwise an empty temporary one is used.</param>
/// <param name="Script">What the executable has to run, if it is only Node.js.</param>
internal sealed partial record ProviderRoute(
    ClientKind Client, string Program, string? AccountFolder = null, string? WorkFolder = null, string? Script = null)
{
    internal static bool IsCage(string? program) => LocalPath.IsNamed(program, Programs.FileName("cage"));

    internal static ProviderRoute Resolve(HostModel model)
    {
        if (!model.IsValid) throw new BridgeError("请选择有效的供应商模型");
        var options = SettingsStore.Load();
        var isOrca = model.Source == "orca";
        var instance = model.Source == "t3" ? Instance(model) : null;
        if (model.Route != HostModel.ConfigurationOf(instance, options, model.Driver))
            throw new BridgeError("实例配置已变更，请重新测试翻译模型");
        if (instance?["environment"] is JsonObject { Count: > 0 } or JsonArray { Count: > 0 })
            throw new BridgeError("该实例使用专属环境，需由宿主管理登录");

        var config = instance?["config"];
        var command = isOrca && model.Driver != "codex" ? options.AgentPaths.GetValueOrDefault(model.Driver) : config.Text("binaryPath");
        var account = Folder(config.Text("homePath"));
        switch (model.Driver)
        {
            case "codex":
                RequireShareable(config);
                var codex = isOrca ? CodexClient.Find(options.CodexPath) : T3Startup.NativeCodex(command);
                if (!LocalPath.IsNamed(codex, CodexClient.FileName)) throw new BridgeError("需要原版 " + CodexClient.FileName);
                return new(ClientKind.Codex, codex, account);
            case "claudeAgent" or "claude" or "cage":
                if (IsCage(command) || LocalPath.IsNamed(command, Programs.FileName("claude-cage")))
                    return new(ClientKind.Cage, Find(command, "claude-cage", "cage"), WorkFolder: CageFolder());
                if (model.Driver == "cage" || LocalPath.Same(model.Instance, "cage")) throw new BridgeError("Cage 原生命令不可用");
                return new(ClientKind.Claude, Find(command, "claude"), account);
            case "antigravity":
                return new(ClientKind.Antigravity, Find(command, "agy"), Folder(config.Text("profileDirectory")) ?? account);
            case "grok":
                return new(ClientKind.Grok, Find(command, "grok"), account);
            case "cursor":
                return CursorClient.Find();
            case "pi":
                return new(ClientKind.Pi, Find(command, "pi"), account);
            case "dsh" when isOrca:
                return Programs.Exists(Programs.DeepSeek) ? new(ClientKind.DeepSeek, Programs.DeepSeek) : throw new BridgeError("未找到 DeepSeek Harness");
            default:
                throw new BridgeError("此驱动没有可用的无工具文本接口");
        }
    }

    static JsonObject Instance(HostModel model)
    {
        var instance = T3Settings.Instances()[model.Instance] as JsonObject;
        // T3 does not list a built-in provider that was never configured.
        if (instance == null && model.Driver == model.Instance) instance = new JsonObject { ["driver"] = model.Driver };
        return instance.Text("driver") == model.Driver && T3Settings.EnabledSetting(instance!) != false
            ? instance!
            : throw new BridgeError("此供应商已移除或停用，请重新选择翻译模型");
    }

    static void RequireShareable(JsonNode? config)
    {
        if (config.Text("setupMode") == "managed") throw new BridgeError("ChatGPT 托管登录仅允许 T3 内部使用");
        if (!string.IsNullOrWhiteSpace(config.Text("shadowHomePath"))) throw new BridgeError("该 Codex 实例使用隔离目录，不能改用其他登录");
        if (config.Text("launchArgs") is { } arguments && !ContextLimitArguments.IsMatch(arguments))
            throw new BridgeError("此实例使用专属启动参数，不能安全复用");
    }

    /// <summary>Arguments that only change context sizes make no difference to a translation.</summary>
    [GeneratedRegex(@"\A(?:\s*(?:-c|--config)\s+[""']?(?:model_context_window|model_auto_compact_token_limit)=\d+[""']?\s*)*\z")]
    private static partial Regex ContextLimitArguments { get; }

    [GeneratedRegex(@"\A(?:[a-z0-9_-]*test|sandbox|linguabridge|translate|temp)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TestFolderName { get; }

    static string? Folder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (path.StartsWith("~/") || path.StartsWith(@"~\")) path = Path.Combine(LocalPath.Profile, path[2..]);
        return LocalPath.IsLocal(path) && Directory.Exists(path) ? path : throw new BridgeError("实例目录不可用，未改用其他账号");
    }

    /// <summary>Finds a client by its configured path, or by name in the usual places when only a name or nothing is configured.</summary>
    static string Find(string? configured, params string[] names)
    {
        var files = names.Select(Programs.FileName).ToArray();
        var isPath = !string.IsNullOrEmpty(configured) && !names.Concat(files).Any(name => LocalPath.Same(configured, name));
        if (isPath)
            return LocalPath.IsLocal(configured) && files.Any(file => LocalPath.IsNamed(configured, file)) && Programs.Exists(configured)
                ? configured
                : throw new BridgeError("找不到该实例的原生命令，或命令不支持纯文本调用");
        return LocalPath.SearchFolders(Programs.ToolFolders).SelectMany(folder => files.Select(file => Path.Combine(folder, file)))
            .FirstOrDefault(Programs.Exists) ?? throw new BridgeError($"未找到 {files[0]}");
    }

    /// <summary>
    /// Cage only runs in folders the user has shared with it. Translations use one that is clearly meant for tests,
    /// never a project, and no further folder is ever shared.
    /// </summary>
    static string CageFolder()
    {
        var list = Path.Combine(LocalPath.Profile, ".claude-cage", "projects.json");
        if (File.Exists(list) && Json.Parse(File.ReadAllText(list))["paths"] is JsonArray shared)
            foreach (var entry in shared)
            {
                if (entry is not JsonValue value || !value.TryGetValue<string>(out var folder)
                    || !LocalPath.IsLocal(folder) || !Directory.Exists(folder)) continue;
                if (LocalPath.IsInside(Install.Home, folder)) return Install.Home;
                if (TestFolderName.IsMatch(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)))) return folder;
            }
        throw new BridgeError("Cage 需要已共享的本机测试目录，未使用工作项目");
    }
}
