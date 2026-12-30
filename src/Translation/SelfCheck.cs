using System.Diagnostics;

namespace LinguaBridge;

/// <summary>Translates a fixed example in both directions, to show that a model can handle the chosen languages.</summary>
internal static class SelfCheck
{
    const string Code = "`TickComponent()`";
    const string Chinese = "请检查移动组件的网络同步，保留 " + Code + "。";
    const string English = "Please check the movement component and keep " + Code + ".";

    internal sealed record Report(bool Ok, string Sent, string Received, long Ms, string MyLanguage, string AiLanguage);

    internal static async Task<Report> Run(Options options, CancellationToken cancel = default)
    {
        var languages = options.Languages;
        var translator = new Translator(options);
        using var limit = options.Limit(cancel);
        var clock = Stopwatch.StartNew();
        string prompt, sent, received;
        if (languages.MyLanguage is "zh" or "en")
        {
            var isChinese = languages.MyLanguage == "zh";
            prompt = isChinese ? Chinese : English;
            var sending = translator.TranslatePrompt(prompt, limit.Token);
            received = await translator.TranslateReply(isChinese ? "The build succeeded. No files were changed." : "构建成功，没有改动文件。", limit.Token);
            sent = await sending;
        }
        else
        {
            // There is no fixed example in this language, so the answer direction provides it.
            prompt = received = await translator.TranslateReply(English, limit.Token);
            sent = await translator.TranslatePrompt(prompt, limit.Token);
        }

        var isTranslated = sent != prompt || languages is { Mine.IsChinese: true, Ai.IsChinese: true };
        var keepsHan = languages.Pair == "zh:en" && TextPatterns.Han.IsMatch(sent);
        if (!isTranslated || keepsHan || !sent.Contains(Code)
            || !languages.Ai.AppearsIn(sent.Replace(Code, "")) || !languages.Mine.AppearsIn(received.Replace(Code, "")))
            throw new BridgeError($"{languages.Mine.Name}与{languages.Ai.Name}双向自检失败，请检查模型是否支持这两种语言");
        return new(true, sent, received, clock.ElapsedMilliseconds, languages.MyLanguage, languages.AiLanguage);
    }
}
