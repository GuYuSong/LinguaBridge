using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>A provider as T3 has it configured, in the words of the console menu.</summary>
internal sealed record T3Provider(string Id, string Name, string Kind, string Driver, string State);

/// <summary>
/// Reads T3's own settings. T3 owns its accounts, clients and providers. The one thing that is ever changed there
/// is the startup command, see <see cref="T3Startup"/>.
/// </summary>
internal static class T3Settings
{
    /// <summary>These drivers are only active once the user has turned them on.</summary>
    static readonly string[] OptionalDrivers = ["antigravity", "cursor", "githubCopilot", "fx", "kiro", "muse", "pi", "opencode"];

    internal static string Root => Environment.GetEnvironmentVariable("T3CODE_HOME") ?? Path.Combine(LocalPath.Profile, ".t3");
    internal static string FilePath => Path.Combine(Root, "userdata", "settings.json");

    /// <summary>True when the user has trusted our frontend folder in T3. Only T3 itself records that decision.</summary>
    internal static bool UsesOurFrontend
    {
        get
        {
            try
            {
                var settings = Json.Parse(File.ReadAllText(Path.Combine(Root, "userdata", "desktop-settings.json")));
                return settings["customFrontend"].Text("directory") is { } folder && Path.IsPathFullyQualified(folder)
                    && LocalPath.Same(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), Install.Frontend);
            }
            catch { return false; }
        }
    }

    internal static JsonObject Instances() =>
        (File.Exists(RequireFilePath()) ? Json.Parse(File.ReadAllText(FilePath))["providerInstances"] as JsonObject : null) ?? new();

    /// <summary>The providers and models as T3 has stored them, without accounts. Without such files, there are none.</summary>
    internal static IEnumerable<JsonNode?> StoredProviders()
    {
        try { return [.. Directory.EnumerateFiles(Path.Combine(Root, "caches"), "*.json").Select(file => Json.TryParse(File.ReadAllText(file)))]; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static string RequireFilePath() =>
        Path.IsPathFullyQualified(FilePath) ? FilePath : throw new BridgeError("请指定绝对路径 T3CODE_HOME");

    /// <summary>The instance's own switch, or null when T3 decides by driver.</summary>
    internal static bool? EnabledSetting(JsonObject instance) => instance.Flag("enabled") ?? instance["config"].Flag("enabled");

    internal static List<T3Provider> Providers()
    {
        var providers = new List<T3Provider>();
        foreach (var (id, value) in Instances())
        {
            if (value is not JsonObject instance) continue;
            var driver = instance.Text("driver") ?? id;
            var config = instance["config"];
            var label = instance.Text("displayName")?.Trim();
            var command = config.Text("binaryPath") ?? "";
            var kind = KindOf(id, driver, label, command, config.Text("setupMode") == "managed");
            var state = !(EnabledSetting(instance) ?? !OptionalDrivers.Contains(driver)) ? "已停用"
                : driver == "grok" ? "已停用的旧驱动"
                : Path.IsPathFullyQualified(command) && !File.Exists(command) ? "未找到命令"
                : driver == "claudeAgent" && command == "" && !HasClaude() ? "待检查 Claude CLI" : "已配置";
            var name = string.IsNullOrWhiteSpace(label) ? id == driver ? kind : id : label;
            providers.Add(new(Printable(id), Printable(name), Printable(kind), Printable(driver), state));
        }
        return providers;
    }

    /// <summary>Several providers share a driver and differ only in how the instance is set up.</summary>
    static string KindOf(string id, string driver, string? label, string command, bool isManaged)
    {
        bool IsCalled(string name) => LocalPath.Same(id, name) || LocalPath.Same(label, name);
        return driver switch
        {
            "antigravity" => "Antigravity",
            "cursor" => "Grok Build",
            "grok" => "Grok Build（旧 ACP）",
            "codex" => isManaged || IsCalled("ChatGPT") ? "ChatGPT" : "Codex",
            "claudeAgent" => IsCalled("Cage") || LocalPath.IsNamed(command, Programs.FileName("claude-cage")) ? "Cage" : "Claude",
            _ => driver
        };
    }

    static bool HasClaude() => LocalPath.SearchFolders(Programs.ToolFolders)
        .Any(folder => Programs.Exists(Path.Combine(folder, Programs.FileName("claude"))) || File.Exists(Path.Combine(folder, "claude.cmd")));

    static string Printable(string text) => new(text.Where(character => !char.IsControl(character)).Take(120).ToArray());
}
