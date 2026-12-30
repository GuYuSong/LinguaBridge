using System.Text.Json;

namespace LinguaBridge;

/// <summary>The chosen language pair and the glossaries of pairs other than Chinese and English (languages.json).</summary>
internal sealed record LanguagePreferences
{
    const string DefaultGlossary = "zh:en";

    public string MyLanguage { get; init; } = "zh";
    public string AiLanguage { get; init; } = "en";
    public Dictionary<string, Dictionary<string, string>> Glossaries { get; init; } = [];

    internal Language Mine => Language.Get(MyLanguage);
    internal Language Ai => Language.Get(AiLanguage);
    internal string Pair => MyLanguage + ":" + AiLanguage;
    string SwappedPair => AiLanguage + ":" + MyLanguage;

    internal Direction ToAi => new(Ai, Mine, IsPrompt: true);
    internal Direction ToMe => new(Mine, Ai, IsAnswer: true);

    /// <summary>The key of the active glossary. Swapping the two languages keeps the same glossary in the same order.</summary>
    internal string GlossaryPair => SwappedPair == DefaultGlossary || Glossaries.ContainsKey(SwappedPair) ? SwappedPair : Pair;

    /// <summary>The Chinese and English glossary is part of settings.json.</summary>
    internal bool UsesDefaultGlossary => GlossaryPair == DefaultGlossary;

    internal static LanguagePreferences Load() => !File.Exists(Install.Languages)
        ? new()
        : JsonSerializer.Deserialize<LanguagePreferences>(SettingsStore.Read(Install.Languages), Json.Editable)
            ?? throw new BridgeError("languages.json 内容无效");

    internal void Validate()
    {
        if (MyLanguage != Mine.Code || AiLanguage != Ai.Code || MyLanguage == AiLanguage)
            throw new BridgeError("我的语言和发给 AI 的语言需要不同");
        if (Glossaries == null) throw new BridgeError("语言术语表无效");
        foreach (var (key, terms) in Glossaries)
        {
            var pair = key.Split(':');
            if (pair.Length != 2 || pair[0] == pair[1] || pair.Any(code => code != Language.Get(code).Code)
                || key is DefaultGlossary or "en:zh" || Glossaries.ContainsKey(pair[1] + ":" + pair[0]))
                throw new BridgeError("语言术语表的语言组合无效");
            Glossary.Validate(terms);
        }
    }
}
