using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// Carries out what the 文/A panels ask for. T3's panel asks through the local service and Orca's through
/// <c>bridge request</c>, so that both offer the same and follow the same rules.
/// </summary>
internal static class PanelRequests
{
    internal static async Task<object> Handle(JsonObject request, Options options, CancellationToken cancel = default)
    {
        var operation = Text(request, "op");
        switch (operation)
        {
            case "status":
                return Status(options);
            case "catalog":
                return Describe(await Catalog(request, options, cancel));
            case "connect":
                return Describe(await ProviderCatalog.Connect(options, cancel));
            case "model":
                var chosen = await ModelFor(request, options, cancel);
                return Status(await chosen.Activate(options, request.Flag("allowApi") == true, cancel));
            case "local-model":
                return Status(await (await Dialogs.PickModel()).Activate(options, accepted: true, cancel));
            case "api-model":
                return Status(await Dialogs.ConfirmInterface(Text(request, "url", 2048), Text(request, "model", 240), request.Text("keyEnv") ?? "")
                    .Activate(options, accepted: true, cancel));
            case "mode" or "languages" or "settings":
                return Status(Change(operation, request, options));
            case "clear":
                if (request.Flag("confirmed") != true) throw new BridgeError("请确认清空译文缓存");
                EncryptedFolder.Translations.RemoveFiles(all: true);
                return Status(options);
            case "startup":
                _ = request.Flag("on") == true ? T3Startup.Connect() : T3Startup.Disconnect();
                return Status(options);
            case "doctor":
                return await SelfCheck.Run(options, cancel);
            case "preview":
                return await Preview(request, options, cancel);
            case "agents":
                return Agent.List(options);
            case "agent":
                return Agent.List(await ChooseProgram(request, options));
            default:
                throw new BridgeError("未知的翻译操作");
        }
    }

    /// <summary>A required text field. Only the message text itself may be empty or have several lines.</summary>
    internal static string Text(JsonObject request, string name, int limit = 512) =>
        request.Text(name) is { } value && value.Length <= limit && (name == "text" || value.Length > 0 && !value.Any(char.IsControl))
            ? value
            : throw new BridgeError("消息字段无效");

    static IEnumerable<object> Describe(IEnumerable<ModelProfile> catalog) => catalog.Select(model => model.Describe(fromCatalog: true));

    static object Status(Options options)
    {
        var model = ModelProfile.Current(options);
        T3Startup.State? startup;
        try { startup = T3Startup.Read(); }
        catch { startup = null; }
        return new
        {
            options.Mode, modelId = model.Id, model = model.Label, ready = model.IsReady,
            models = ModelCatalog.List(options).Select(entry => entry.Describe()),
            options.Languages.MyLanguage, options.Languages.AiLanguage, languages = Language.All,
            glossary = options.Terms, options.Languages.GlossaryPair,
            progress = options.TranslateProgress, originals = options.ShowOriginals, options.Cache, idle = options.IdleSeconds, ProviderCatalog.HasOrca,
            startup?.AutoStart, startup?.InstanceId, startup?.Connected, Install.Version
        };
    }

    /// <summary>
    /// The models that T3 or Orca offers, or that Grok Build has offered when it was connected. T3's window sends its list, and
    /// Orca is asked for its own, unless the stored one is enough.
    /// </summary>
    static async Task<List<ModelProfile>> Catalog(JsonObject request, Options options, CancellationToken cancel) => request.Text("source") switch
    {
        "orca" when request.Flag("stored") == true => ProviderCatalog.StoredFromOrca(options),
        "orca" => await ProviderCatalog.FromOrca(options, cancel),
        "client" => ProviderCatalog.StoredFromClient(options),
        "t3" => ProviderCatalog.FromT3(T3Settings.StoredProviders(), options),
        _ => ProviderCatalog.FromT3(request["providers"] as JsonArray ?? throw new BridgeError("请刷新供应商模型列表"), options)
    };

    static async Task<ModelProfile> ModelFor(JsonObject request, Options options, CancellationToken cancel)
    {
        var id = Text(request, "id");
        if (request["providers"] == null && request["source"] == null)
        {
            var known = ModelCatalog.Find(options, id);
            return known.Host == null ? known : throw new BridgeError("请在模型列表中重新选择");
        }
        // The user has chosen from the stored list. Whether the model still works is tested anyway.
        var stored = request.Text("source") == "orca" ? ProviderCatalog.StoredFromOrca(options) : [];
        return stored.FirstOrDefault(model => model.Id == id)
            ?? (await Catalog(request, options, cancel)).FirstOrDefault(model => model.Id == id)
            ?? throw new BridgeError("模型已变更，请刷新后再选");
    }

    static Options Change(string operation, JsonObject request, Options options)
    {
        RequireSamePair(request, options, "翻译语言已在其他窗口更改，请重新打开面板");
        var updated = operation switch
        {
            "mode" => options with { Mode = Text(request, "mode") },
            "languages" => options.WithLanguages(Text(request, "myLanguage", 16), Text(request, "aiLanguage", 16)),
            _ => options.WithChanges(request["changes"] as JsonObject ?? throw new BridgeError("设置无效"))
        };
        SettingsStore.Replace(options, updated);
        return updated;
    }

    /// <summary>The path comes from a dialog on this computer, never from the panel.</summary>
    static async Task<Options> ChooseProgram(JsonObject request, Options options)
    {
        var id = Text(request, "id");
        var agent = Agent.List(options).FirstOrDefault(agent => agent.Id == id) ?? throw new BridgeError("未知客户端");
        return Agent.SetProgram(options, id, request.Flag("reset") == true ? "" : await Dialogs.PickProgram(agent.Label, Agent.ProgramOf(options, id)));
    }

    static void RequireSamePair(JsonObject request, Options options, string message)
    {
        if (request.Text("pair") is { } pair && pair != options.Languages.Pair) throw new BridgeError(message);
    }

    static async Task<object> Preview(JsonObject request, Options options, CancellationToken cancel)
    {
        const string changed = "语言或模型已在其他窗口更改，请重新打开面板";
        RequireSamePair(request, options, changed);
        if (request.Text("modelId") is { } modelId && modelId != ModelProfile.Current(options).Id) throw new BridgeError(changed);
        using var limit = options.Limit(cancel);
        return new { text = await new Translator(options).TranslateInto(Text(request, "target"), Text(request, "text", 4000), limit.Token) };
    }
}
