using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Turns the model lists of T3, Orca and Grok Build into translation models.</summary>
internal static class ProviderCatalog
{
    /// <summary>Orca's last list. It needs up to half a minute to ask every client for a new one.</summary>
    static string OrcaPath => Path.Combine(Install.Home, "orca-models.json");

    /// <summary>The last list of the client of Grok Build, which only exists after the user has connected it.</summary>
    static string ClientPath => Path.Combine(Install.Home, "grok-models.json");

    static string Orca => Path.Combine(LocalPath.LocalAppData, "Programs", "Orca", "resources", "bin", "orca.exe");

    internal static bool HasOrca => File.Exists(Orca);

    /// <summary>
    /// T3's window sends the public part of its list. Orca's panel gets what T3 has stored of it. Everything that matters
    /// is read from T3's own settings again.
    /// </summary>
    internal static List<ModelProfile> FromT3(IEnumerable<JsonNode?> providers, Options options)
    {
        var instances = T3Settings.Instances();
        var models = new List<ModelProfile>();
        foreach (var provider in providers.OfType<JsonObject>().Take(256))
        {
            var id = provider.Text("instanceId");
            var driver = provider.Text("driver");
            if (!HostModel.IsText(id, 256) || !HostModel.IsText(driver, 80) || provider.Flag("enabled") == false
                || provider["models"] is not JsonArray offered) continue;
            // An instance without settings of its own is the built-in one, named after its driver.
            var instance = instances[id!] as JsonObject;
            if (instance == null ? id != driver : instance.Text("driver") != driver || instance.Flag("enabled") == false) continue;

            var name = provider.Text("displayName");
            if (!HostModel.IsText(name, 180)) name = instance.Text("displayName") ?? id;
            string route;
            try { route = HostModel.ConfigurationOf(instance ?? new JsonObject(), options, driver!); }
            catch { route = Fingerprint.Of(new { id, driver }); }
            var blocked = provider.Flag("installed") == false ? "尚未安装"
                : (provider.Text("auth") ?? provider["auth"].Text("status")) == "unauthenticated" ? "需要在 T3 登录" : null;
            Add(models, offered.OfType<JsonObject>().Take(4096), "slug", "name",
                (slug, label) => new HostModel("t3", id!, driver!, name!, slug, label, route), blocked);
        }
        return models.DistinctBy(model => model.Id).ToList();
    }

    /// <summary>Asks the Orca on this computer. A paired remote one never answers in its place.</summary>
    internal static async Task<List<ModelProfile>> FromOrca(Options options, CancellationToken cancel = default)
    {
        if (!HasOrca) throw new BridgeError("未找到 Orca 本机命令");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(70));
        var answer = await ProviderProcess.Run(
            ProviderProcess.Command(Orca, ["agent", "models", "--environment", "local", "--json"], Install.Home),
            "", "读取 Orca 模型失败，请确认 Orca 已打开", limit.Token);
        if (Json.Parse(answer)["result"] is not JsonArray providers) throw new BridgeError("没有收到 Orca 模型列表");
        Store(OrcaPath, new { providers });
        return FromOrca(providers, options);
    }

    /// <summary>What Orca has offered last time, or nothing.</summary>
    internal static List<ModelProfile> StoredFromOrca(Options options) => FromOrca(Stored(OrcaPath, "providers"), options);

    /// <summary>
    /// Asks the client of Grok Build itself, so that T3 and Orca need not offer its models. The user may have to sign in to it
    /// in the browser first, see <see cref="CursorClient"/>.
    /// </summary>
    internal static async Task<List<ModelProfile>> Connect(Options options, CancellationToken cancel)
    {
        var models = await CursorClient.Connect(cancel);
        Store(ClientPath, new { models });
        return FromClient(models, options);
    }

    /// <summary>What Grok Build has offered when it was connected, or nothing.</summary>
    internal static List<ModelProfile> StoredFromClient(Options options) => FromClient(Stored(ClientPath, "models"), options);

    static void Store(string path, object list)
    {
        try { TextFile.Save(path, Json.Write(list)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* It is only read again sooner. */ }
    }

    static JsonArray Stored(string path, string name)
    {
        try { return Json.Parse(File.ReadAllText(path))[name] as JsonArray ?? []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    static List<ModelProfile> FromClient(JsonArray offered, Options options)
    {
        const string driver = "cursor";
        var models = new List<ModelProfile>();
        var route = HostModel.ConfigurationOf(null, options, driver);
        Add(models, offered.OfType<JsonObject>(), "value", "name",
            (slug, label) => new HostModel("client", "cursor-agent", driver, "Grok Build", slug, label, route));
        return models.DistinctBy(model => model.Id).ToList();
    }

    static List<ModelProfile> FromOrca(JsonArray providers, Options options)
    {
        var models = new List<ModelProfile>();
        foreach (var provider in providers.OfType<JsonObject>())
        {
            if (provider.Text("agent") is not { } driver || provider["models"] is not JsonArray offered) continue;
            var name = driver switch
            {
                "codex" => "Codex",
                "claude" => ProviderRoute.IsCage(options.AgentPaths.GetValueOrDefault("claude")) ? "Claude / Cage" : "Claude",
                "antigravity" => "Antigravity",
                "cursor" => "Cursor",
                "grok" => "Grok Build",
                "dsh" => "DeepSeek Harness",
                _ => driver
            };
            var route = HostModel.ConfigurationOf(null, options, driver);
            Add(models, offered.OfType<JsonObject>(), "id", "label",
                (slug, label) => new HostModel("orca", driver, driver, name, slug, label, route));
        }
        return models.DistinctBy(model => model.Id).ToList();
    }

    static void Add(List<ModelProfile> models, IEnumerable<JsonObject> offered, string idField, string nameField,
        Func<string, string, HostModel> create, string? blocked = null)
    {
        // Looking up a provider takes time and gives the same answer for all of its models.
        (ProviderRoute? Route, string? Problem)? found = null;
        foreach (var entry in offered)
        {
            if (entry.Text(idField) is not { } slug) continue;
            var host = create(slug, entry.Text(nameField) is { } label && HostModel.IsText(label, 256) ? label : slug);
            if (!host.IsValid) continue;
            var (route, problem) = found ??= host.LookUp();
            models.Add(ModelProfile.Provider(host,
                entry.Flag("unavailable") == true || entry.Flag("isUnavailable") == true ? "宿主暂不可用"
                : entry.Flag("supportsTextGeneration") == false ? "不支持文本生成"
                : blocked ?? problem) with { Account = host.AccountOn(route) });
        }
    }
}
