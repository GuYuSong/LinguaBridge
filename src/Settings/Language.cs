using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// The languages of the Hy-MT3 model card. Only names from this table ever reach a prompt, never text sent by a client.
/// The panels get the public part of it to choose from.
/// </summary>
internal sealed class Language
{
    const string Han = @"\u3400-\u9fff\uf900-\ufaff";
    const string Latin = @"A-Za-z\u00c0-\u024f\u1e00-\u1eff";
    const string Cyrillic = @"\u0400-\u052f";
    const string Arabic = @"\u0600-\u06ff\u0750-\u077f\u08a0-\u08ff";
    const string Devanagari = @"\u0900-\u097f";
    const string Bengali = @"\u0980-\u09ff";
    const string Hebrew = @"\u0590-\u05ff";

    internal static readonly IReadOnlyList<Language> All =
    [
        new("zh", "中文（简体）", Han, "简体中文") { Tag = "zh-Hans", Aliases = "简体中文 简中 zh-cn zh-hans" },
        new("en", "英文", Latin, "英语") { Aliases = "英语" },
        new("ja", "日语", Han + @"\u3040-\u30ff\uff66-\uff9f") { Aliases = "日文 日本語 jp" },
        new("ko", "韩语", @"\u1100-\u11ff\u3130-\u318f\uac00-\ud7af") { Aliases = "韩文 韩国语 kr" },
        new("zh-TR", "中文（繁体）", Han, "繁体中文") { Tag = "zh-Hant", Aliases = "繁体中文 繁體中文 繁中 zh-tw zh-hant" },
        new("fr", "法语"), new("de", "德语"), new("es", "西班牙语"),
        new("pt", "葡萄牙语"), new("ru", "俄语", Cyrillic), new("it", "意大利语"), new("ar", "阿拉伯语", Arabic),
        new("yue", "粤语", Han) { Aliases = "广东话 廣東話 粤语" }, new("vi", "越南语"), new("th", "泰语", @"\u0e00-\u0e7f"), new("id", "印尼语"),
        new("nl", "荷兰语"), new("tr", "土耳其语"), new("pl", "波兰语"), new("hi", "印地语", Devanagari),
        new("uk", "乌克兰语", Cyrillic), new("ms", "马来语"), new("tl", "菲律宾语") { Tag = "fil" }, new("km", "高棉语", @"\u1780-\u17ff"),
        new("my", "缅甸语", @"\u1000-\u109f"), new("fa", "波斯语", Arabic), new("gu", "古吉拉特语", @"\u0a80-\u0aff"), new("ur", "乌尔都语", Arabic),
        new("te", "泰卢固语", @"\u0c00-\u0c7f"), new("mr", "马拉地语", Devanagari), new("he", "希伯来语", Hebrew), new("bn", "孟加拉语", Bengali),
        new("cs", "捷克语"), new("ta", "泰米尔语", @"\u0b80-\u0bff"), new("bo", "藏语", @"\u0f00-\u0fff"), new("ug", "维吾尔语", Arabic),
        new("mn", "蒙古语（传统蒙文）", @"\u1800-\u18af", "传统蒙古语") { Tag = "mn-Mong", IsUnreliable = true },
        new("mn-Cyrl", "蒙古语（西里尔字母）", Cyrillic, "西里尔蒙古语"),
        new("kk", "哈萨克语（阿拉伯字母）", Arabic, "阿拉伯字母哈萨克语") { Tag = "kk-Arab" }, new("kk-Cyrl", "哈萨克语（西里尔字母）", Cyrillic, "西里尔哈萨克语"),
        new("el", "希腊语", @"\u0370-\u03ff\u1f00-\u1fff"), new("ro", "罗马尼亚语"), new("hu", "匈牙利语"), new("bg", "保加利亚语", Cyrillic),
        new("sr", "塞尔维亚语", Cyrillic + Latin), new("hr", "克罗地亚语"), new("sk", "斯洛伐克语"), new("sl", "斯洛文尼亚语"),
        new("sq", "阿尔巴尼亚语") { IsUnreliable = true }, new("mk", "马其顿语", Cyrillic), new("be", "白俄罗斯语", Cyrillic), new("lt", "立陶宛语"),
        new("lv", "拉脱维亚语"), new("et", "爱沙尼亚语"), new("fi", "芬兰语"), new("sv", "瑞典语"),
        new("da", "丹麦语"), new("nb", "挪威语"), new("nn", "新挪威语") { IsUnreliable = true }, new("is", "冰岛语") { IsUnreliable = true },
        new("ga", "爱尔兰语") { IsUnreliable = true }, new("gd", "苏格兰盖尔语"), new("cy", "威尔士语"), new("ca", "加泰罗尼亚语"),
        new("gl", "加利西亚语"), new("eu", "巴斯克语"), new("af", "南非荷兰语"), new("lb", "卢森堡语"),
        new("mt", "马耳他语"), new("eo", "世界语"), new("yi", "意第绪语", Hebrew) { IsUnreliable = true }, new("hy", "亚美尼亚语", @"\u0530-\u058f"),
        new("ka", "格鲁吉亚语", @"\u10a0-\u10ff\u1c90-\u1cbf"), new("az", "阿塞拜疆语", Cyrillic + Latin),
        new("uz", "乌兹别克语", Cyrillic + Latin), new("ky", "吉尔吉斯语", Cyrillic),
        new("tk", "土库曼语", Cyrillic + Latin), new("tg", "塔吉克语", Cyrillic), new("tt", "鞑靼语", Cyrillic), new("ba", "巴什基尔语", Cyrillic),
        new("ku", "库尔德语", Arabic + Latin), new("ckb", "中库尔德语", Arabic), new("ps", "普什图语", Arabic), new("ne", "尼泊尔语", Devanagari),
        new("si", "僧伽罗语", @"\u0d80-\u0dff"), new("pa", "旁遮普语", @"\u0a00-\u0a7f" + Arabic), new("sd", "信德语", Arabic + Devanagari), new("as", "阿萨姆语", Bengali),
        new("or", "奥里亚语", @"\u0b00-\u0b7f"), new("kn", "卡纳达语", @"\u0c80-\u0cff") { IsUnreliable = true }, new("ml", "马拉雅拉姆语", @"\u0d00-\u0d7f"), new("sa", "梵语", Devanagari),
        new("lo", "老挝语", @"\u0e80-\u0eff"), new("jv", "爪哇语"), new("su", "巽他语") { IsUnreliable = true }, new("ceb", "宿务语"),
        new("war", "瓦瑞语"), new("sw", "斯瓦希里语"), new("am", "阿姆哈拉语", @"\u1200-\u137f"), new("so", "索马里语"),
        new("mg", "马达加斯加语"), new("ht", "海地克里奥尔语")
    ];

    static readonly Dictionary<string, Language> ByCode = All.ToDictionary(language => language.Code, StringComparer.OrdinalIgnoreCase);

    readonly string script;
    Regex? letters;

    Language(string code, string name, string script = Latin, string? promptName = null)
    {
        Code = code;
        Name = name;
        PromptName = promptName ?? name;
        this.script = script;
    }

    public string Code { get; }
    public string Name { get; }

    /// <summary>The standard language tag, where the model uses a code of its own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Tag { get; private init; }

    /// <summary>Other names people search for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Aliases { get; private init; }

    /// <summary>Round trips through the default model changed the meaning noticeably.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsUnreliable { get; private init; }

    /// <summary>The name used in prompts, where it must not be ambiguous.</summary>
    internal string PromptName { get; }

    internal bool IsChinese => Code is "zh" or "zh-TR" or "yue";

    /// <summary>Written without spaces between words, so the same meaning takes fewer characters.</summary>
    internal bool IsCompact => IsChinese || Code is "ja" or "th" or "km" or "lo" or "my";

    /// <summary>Large numbers go up in steps of ten thousand, see <see cref="Amount"/>.</summary>
    internal bool CountsInMyriads => IsChinese || Code is "ja" or "ko";

    internal static Language Get(string? code) =>
        code != null && ByCode.TryGetValue(code, out var language) ? language : throw new BridgeError("请从语言列表中选择有效的语言");

    /// <summary>True when the text contains a letter of this language's script.</summary>
    internal bool AppearsIn(string text) =>
        (letters ??= new Regex($@"(?=\p{{L}})[{script}]", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(TextPatterns.Timeout))).IsMatch(text);
}
