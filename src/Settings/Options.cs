using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace LinguaBridge;

/// <summary>
/// The content of settings.json. T3, Orca and the console menu share it, and property names and their order are the file format.
/// </summary>
internal sealed record Options
{
    /// <summary>"zh" while translation is on, whatever the language pair, or "off".</summary>
    public string Mode { get; init; } = "zh";

    /// <summary>Which kind of model translates: "local" (GGUF file), "openai" (HTTP interface) or "host" (a provider's own client).</summary>
    public string Backend { get; init; } = "local";
    public string ModelPath { get; init; } = "";
    public HostModel? HostSelection { get; init; }
    public List<ModelProfile> TranslationModels { get; init; } = [];
    public string CodexPath { get; init; } = "";
    public Dictionary<string, string> AgentPaths { get; init; } = [];
    public string ApiUrl { get; init; } = "";
    public string ApiModel { get; init; } = "";
    public string ApiKeyEnv { get; init; } = Install.DefaultKeyVariable;
    public int IdleSeconds { get; init; } = 180;
    public int TimeoutSeconds { get; init; } = 45;
    public bool Cache { get; init; } = true;
    public bool TranslateProgress { get; init; } = true;

    [JsonPropertyName("t3FoldEnglish")]
    public bool ShowOriginals { get; init; } = true;

    [JsonPropertyName("glossary")]
    public Dictionary<string, string> DefaultTerms { get; init; } = Glossary.Default;

    [JsonIgnore] public LanguagePreferences Languages { get; init; } = new();
    [JsonIgnore] public bool Enabled => Mode != "off";
    [JsonIgnore] public string LocalModel => string.IsNullOrWhiteSpace(ModelPath) ? Install.DefaultModel : ModelPath;

    /// <summary>The glossary of the active language pair.</summary>
    [JsonIgnore] public Dictionary<string, string> Terms => Languages.UsesDefaultGlossary
        ? DefaultTerms
        : Languages.Glossaries.GetValueOrDefault(Languages.GlossaryPair) ?? [];

    internal Options WithLanguages(string mine, string ai) => (this with
    {
        Languages = Languages with { MyLanguage = Language.Get(mine).Code, AiLanguage = Language.Get(ai).Code }
    }).Validate();

    internal Options WithTerms(Dictionary<string, string>? terms)
    {
        Glossary.Validate(terms);
        if (Languages.UsesDefaultGlossary) return this with { DefaultTerms = terms };
        var glossaries = new Dictionary<string, Dictionary<string, string>>(Languages.Glossaries);
        if (terms.Count == 0) glossaries.Remove(Languages.GlossaryPair);
        else glossaries[Languages.GlossaryPair] = terms;
        return this with { Languages = Languages with { Glossaries = glossaries } };
    }

    /// <summary>Applies the changes a client may make by name. Models and program paths have their own, checked ways.</summary>
    internal Options WithChanges(JsonObject changes)
    {
        var updated = this;
        foreach (var (name, value) in changes)
        {
            if (value == null) throw new BridgeError("设置不能为空");
            updated = name switch
            {
                "mode" => updated with { Mode = value.GetValue<string>() },
                "cache" => updated with { Cache = value.GetValue<bool>() },
                "progress" => updated with { TranslateProgress = value.GetValue<bool>() },
                "originals" => updated with { ShowOriginals = value.GetValue<bool>() },
                "idle" => updated with { IdleSeconds = value.GetValue<int>() },
                "glossary" => updated.WithTerms(value.Deserialize<Dictionary<string, string>>()),
                _ => throw new BridgeError("不支持此设置")
            };
        }
        return updated;
    }

    internal const string ModelChanged = "翻译模型已变更，保留本轮原文。";

    /// <summary>
    /// Whether answers may still be translated with the settings their question was asked with. Text must not go to
    /// a service the user has switched away from.
    /// </summary>
    internal bool Allows(Options earlier) =>
        Enabled && (earlier.Backend == "local" || ModelProfile.Current(earlier).Id == ModelProfile.Current(this).Id);

    /// <summary>These settings after a change during a turn. Its language and model stay, everything else takes effect at once.</summary>
    internal Options Following(Options current) =>
        this with { Cache = current.Cache, TranslateProgress = current.TranslateProgress, ShowOriginals = current.ShowOriginals };

    /// <summary>How long the translation of one text may take. Some provider models always think first, which can take a minute.</summary>
    internal TimeSpan TimeLimit => TimeSpan.FromSeconds(Backend == "host" ? Math.Max(TimeoutSeconds, 120) : TimeoutSeconds);

    /// <summary>A token that ends with the given one, or when a translation has taken too long.</summary>
    internal CancellationTokenSource Limit(CancellationToken cancel = default)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeLimit);
        return limit;
    }

    internal Options Validate()
    {
        if (Mode is not ("zh" or "off")) throw new BridgeError("mode 须为 zh 或 off");
        if (Backend is not ("local" or "openai" or "host")) throw new BridgeError("翻译服务类型无效");
        if (AgentPaths == null || AgentPaths.Any(pair => !Agent.Accepts(pair.Key, pair.Value)))
            throw new BridgeError("agentPaths 仅接受 claude、cage、antigravity、grok 的原版 EXE 完整路径");
        if (TimeoutSeconds is < 5 or > 180 || IdleSeconds is < 10 or > 3600)
            throw new BridgeError("timeoutSeconds 范围是 5–180，idleSeconds 范围是 10–3600");
        Glossary.Validate(DefaultTerms);
        Languages.Validate();
        ModelProfile.Current(this).Validate();
        if (TranslationModels == null || TranslationModels.Count > 100 || TranslationModels.Any(model => model == null))
            throw new BridgeError("最多保存 100 个翻译模型");
        foreach (var model in TranslationModels)
        {
            if (model.Host != null) throw new BridgeError("宿主模型须从客户端实时读取");
            model.Validate();
        }
        return this;
    }
}
