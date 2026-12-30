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

    /// <param name="text">The segment, with tokens in place of everything that stays as it is.</param>
    /// <param name="context">What a short text belongs to, for example the question to an option. It is not translated.</param>
    internal async Task<string> Translate(string text, string context = "")
    {
        var hints = Hints(text);
        var answer = await Ask(text, hints, context);
        // A provider's model does not repeat its mistake every time, and one bad segment would cost the whole text.
        // Any model can also take words from the context into its answer.
        if ((batch != null || context != "") && (ProblemIn(text, answer) != null || !Tokens(text).SequenceEqual(Tokens(answer))))
            answer = await Ask(text, hints, "");
        if (ProblemIn(text, answer) is not { } problem) return answer;
        return direction.IsAnswer ? text : throw new BridgeError(problem);
    }

    Task<string> Ask(string text, string hints, string context) => batch != null
        ? batch.Translate(target.PromptName, hints, context, text)
        : Ask(new ModelQuery(hints + (context == ""
                ? $"将以下文本翻译为{target.PromptName}，注意只需要输出翻译后的结果，不要额外解释：\n{text}"
                : $"{context}\n参考上面的信息，把下面的文本翻译成{target.PromptName}，注意不需要翻译上文，也不要额外解释：\n{text}"),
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
        // "一百零五个" can become a plain "105".
        if ((direction.IsPrompt || target.Code == "mn") && !target.AppearsIn(result) && (TextPatterns.Letter.IsMatch(result) || !TextPatterns.Number.IsMatch(result)))
            return $"未获得{target.Name}译文，请先预览或关闭翻译后直发";
        if (target.Code == "en" && IsProhibition(text, answer)
            && (!TextPatterns.Negation.IsMatch(answer) || TextPatterns.DoubleNegation.IsMatch(answer)))
            return "译文中的否定指令可能有误，请先预览或关闭翻译后直发";
        return HasSameNumbers(source, result) ? null : "译文中的数字发生变化，请检查后重试或关闭翻译后直发";
    }

    /// <summary>"这个类别改" can mean "do not change this class" and "this category". The translation tells which one it is.</summary>
    static bool IsProhibition(string text, string answer) =>
        TextPatterns.Prohibition.IsMatch(text) && !(text.Contains("类别") && answer.Contains("categor", StringComparison.OrdinalIgnoreCase));

    /// <summary>A number that only one of the texts contains must have a name in the other one: "3 May" is "5月3日", and "一百" is "100".</summary>
    bool HasSameNumbers(string source, string result)
    {
        var missing = Numbers(source);
        var added = Numbers(result).FindAll(number => !missing.Remove(number));
        return missing.TrueForAll(NumberWords.In(result).Remove)
            && (!NumberWords.AreKnownIn(direction.Source) || added.TrueForAll(NumberWords.In(source).Remove));
    }

    /// <summary>All numbers in digits. One with several points, such as a version, has no value that could be compared.</summary>
    static List<string> Numbers(string text)
    {
        var amounts = new List<decimal>();
        text = Amount.TakeFrom(text, amounts);
        return [.. amounts.Select(Amount.Plain), .. TextPatterns.Number.Matches(text).Select(number =>
            number.Length > 20 || number.Value.Count(sign => sign == '.') > 1 ? number.Value : Amount.Plain(Amount.Parse(number.Value)))];
    }

    static IEnumerable<string> Tokens(string text) =>
        TextPatterns.Token.Matches(text).Select(token => token.Value).Order(StringComparer.Ordinal);
}
