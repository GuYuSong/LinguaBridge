namespace LinguaBridge;

/// <summary>Sends single segments to the chosen model and refuses implausible results.</summary>
internal sealed class SegmentTranslator(Options options, Direction direction, CancellationToken cancel)
{
    const int MaxGlossaryHints = 16, MaxTokenHints = 8;

    /// <summary>Limits the requests of all chats in this process together.</summary>
    static readonly SemaphoreSlim Slots = new(3);

    /// <summary>The default model tends to leave these words of a test report untranslated.</summary>
    static readonly (string English, string Chinese)[] TestResults = [("passed", "通过"), ("failed", "失败"), ("skipped", "跳过")];

    readonly Language target = direction.Target;
    readonly bool isLocal = options.Backend == "local";
    readonly ProviderBatch? batch = options.Backend == "host" ? new(ModelProfile.Current(options), cancel) : null;

    internal async Task<string> Translate(string text)
    {
        var hints = Hints(text);
        var answer = await Ask(text, hints);
        // A provider's model does not repeat its mistake every time, and one bad segment would cost the whole text.
        if (batch != null && (ProblemIn(text, answer) != null || !Tokens(text).SequenceEqual(Tokens(answer)))) answer = await Ask(text, hints);
        return ProblemIn(text, answer) is { } problem ? throw new BridgeError(problem) : answer;
    }

    Task<string> Ask(string text, string hints) => batch != null
        ? batch.Translate(target.PromptName, hints, text)
        : Ask(new ModelQuery($"{hints}将以下文本翻译为{target.PromptName}，注意只需要输出翻译后的结果，不要额外解释：\n{text}",
            MaxTokens(text), target.Code == "mn" && ModelProfile.Current(options).IsDefault));

    async Task<string> Ask(ModelQuery query)
    {
        await Slots.WaitAsync(cancel);
        try
        {
            if (isLocal) return await TranslationEngine.Complete(ModelProfile.Current(options), query, cancel);
            var url = new Uri(options.ApiUrl);
            var key = ModelProfile.ReadKey(options.ApiKeyEnv);
            if (!url.IsLoopback && key == null) throw new BridgeError($"未设置环境变量 {options.ApiKeyEnv}");
            return await ChatCompletions.Complete(url, options.ApiModel, key, query, cancel);
        }
        finally { Slots.Release(); }
    }

    /// <summary>A ceiling, not an expected length. Traditional Mongolian takes far more tokens than the Chinese it comes from.</summary>
    int MaxTokens(string text) => target.Code == "mn"
        ? Math.Clamp(text.Length * 14 + 128, 384, ModelQuery.TokenLimit)
        : Math.Clamp(text.Length * 6 + 64, 256, ModelQuery.TokenLimit);

    /// <summary>The terms that occur in this segment, in the wording the default model was trained with.</summary>
    string Hints(string text)
    {
        var terms = new List<(string Source, string Target)>();
        var pair = options.Languages.GlossaryPair.Split(':');
        if (pair.Contains(target.Code))
            terms.AddRange(options.Terms
                .Select(term => target.Code == pair[1] ? (Source: term.Key, Target: term.Value) : (Source: term.Value, Target: term.Key))
                .Where(term => Mentions(text, term.Source))
                .OrderByDescending(term => term.Source.Length).Take(MaxGlossaryHints));
        if (isLocal && target.Code == "zh" && TextPatterns.TestReport.IsMatch(text))
            foreach (var (english, chinese) in TestResults)
                if (Mentions(text, english) && !terms.Any(term => LocalPath.Same(term.Source, english))) terms.Add((english, chinese));
        if (isLocal && target.Code == "en" && TextPatterns.CommitProhibited.IsMatch(text) && !terms.Any(term => term.Source.Contains("提交")))
            terms.Add(("提交", "commit"));
        // A provider's model is told about these tokens once for all segments.
        if (batch == null) terms.AddRange(TextPatterns.Token.Matches(text).Take(MaxTokenHints).Select(token => (token.Value, token.Value)));
        return terms.Count == 0 ? "" : "参考下面的翻译：\n" + string.Concat(terms.Select(term => $"{term.Source} 翻译成 {term.Target}\n"));
    }

    static bool Mentions(string text, string term) => text.Contains(term, StringComparison.OrdinalIgnoreCase);

    /// <summary>Why this cannot be a translation of the text, or null.</summary>
    string? ProblemIn(string text, string answer)
    {
        var source = TextPatterns.Token.Replace(text, "");
        var result = TextPatterns.Token.Replace(answer, "");
        if (answer.Length > Math.Max(180, text.Length * 9) || answer.AsSpan().ContainsAny('\n', '\r')
            || TextPatterns.ControlToken.IsMatch(answer) || PromptReferences.HasMarker(answer)
            || TextPatterns.Repetition.IsMatch(result) && !TextPatterns.Repetition.IsMatch(source))
            return "译文结构异常";
        if ((direction.IsPrompt || target.Code == "mn") && !target.AppearsIn(result))
            return $"未获得{target.Name}译文，请先预览或关闭翻译后直发";
        if (target.Code == "en" && TextPatterns.Prohibition.IsMatch(text)
            && (!TextPatterns.Negation.IsMatch(answer) || TextPatterns.DoubleNegation.IsMatch(answer)))
            return "译文中的否定指令可能有误，请先预览或关闭翻译后直发";
        return Numbers(source).SequenceEqual(Numbers(result)) ? null : "译文中的数字发生变化，请检查后重试或关闭翻译后直发";
    }

    static IEnumerable<string> Numbers(string text) =>
        TextPatterns.Number.Matches(text).Select(number => number.Value).Order(StringComparer.Ordinal);

    static IEnumerable<string> Tokens(string text) =>
        TextPatterns.Token.Matches(text).Select(token => token.Value).Order(StringComparer.Ordinal);
}
