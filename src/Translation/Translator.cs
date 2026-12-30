using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Translates Markdown with the settings of one conversation turn.</summary>
internal sealed class Translator(Options options)
{
    const int MaxLength = 1_000_000, MaxContext = 1000;

    internal Options Options => options;

    /// <summary>Translates what the user has written for the AI. If it begins with a command of the AI tool, that stays as it is.</summary>
    internal async Task<string> TranslatePrompt(string text, CancellationToken cancel)
    {
        var direction = options.Languages.ToAi;
        if (!direction.AppliesTo(text)) return text;
        if (TextPatterns.Command.Match(text) is { Success: true } command)
            return command.Groups["title"].Success ? text : command.Value + await Translate(text[command.Length..], direction, cancel);
        return TextPatterns.WholeQuote.Match(text) is { Success: true } quote
            ? quote.Groups["before"].Value + await Translate(quote.Groups["words"].Value, direction, cancel) + quote.Groups["after"].Value
            : await Translate(text, direction, cancel);
    }

    internal Task<string> TranslateReply(string text, CancellationToken cancel) => Translate(text, options.Languages.ToMe, cancel);

    /// <summary>Translates the next prompt that the AI suggests to the user. Commands of the AI tool stay as they are.</summary>
    internal Task<string> TranslateSuggestion(string text, CancellationToken cancel) =>
        text.TrimStart().StartsWith('/') ? Task.FromResult(text) : TranslateReply(text, cancel);

    internal Task<string> TranslateInto(string languageCode, string text, CancellationToken cancel) =>
        Translate(text, new Direction(Language.Get(languageCode)), cancel);

    /// <summary>
    /// Translates an inquiry, which is a question that the AI asks the user. Its title and its options are too short to
    /// be clear without the question. A text that cannot be translated stays as it is, and the first reason is returned.
    /// </summary>
    /// <param name="texts">The title, the question, and then the name and the description of every option.</param>
    internal async Task<(string[] Texts, string? Warning)> TranslateInquiry(IReadOnlyList<string> texts, CancellationToken cancel)
    {
        var direction = options.Languages.ToMe with { IsAnswer = false };
        var model = new SegmentTranslator(options, direction, cancel);
        string? warning = null;
        var shown = await Task.WhenAll(texts.Select(Show));
        // Two options must not get the same name.
        foreach (var same in Enumerable.Range(1, shown.Length / 2 - 1).Select(option => option * 2).GroupBy(name => shown[name]).Where(same => same.Count() > 1).ToList())
            foreach (var name in same) shown[name] += $" ({texts[name]})";
        return (shown, warning);

        async Task<string> Show(string text, int position)
        {
            var context = texts[position == 1 ? 0 : 1];
            try { return await Translate(text, model, direction, cancel, context.Length <= MaxContext ? context : context[..MaxContext]); }
            catch (Exception error)
            {
                warning ??= BridgeError.Describe(error);
                return text;
            }
        }
    }

    /// <summary>Translates the text of one prompt part and moves its file references to their new positions.</summary>
    internal async Task<string> TranslatePart(JsonObject part, CancellationToken cancel)
    {
        var text = part.Text("text")!;
        if (!options.Languages.ToAi.AppliesTo(text)) return text;
        return PromptReferences.In(part, text) is { } references
            ? references.Restore(await TranslatePrompt(references.Mask(), cancel))
            : await TranslatePrompt(text, cancel);
    }

    Task<string> Translate(string text, Direction direction, CancellationToken cancel) =>
        Translate(text, new SegmentTranslator(options, direction, cancel), direction, cancel);

    static async Task<string> Translate(string text, SegmentTranslator model, Direction direction, CancellationToken cancel, string context = "")
    {
        if (!direction.AppliesTo(text) || Json.IsDocument(text)) return text;
        if (text.Length > MaxLength) throw new BridgeError("文本过长，请拆分为多条消息");
        return await new TextTranslation(model, direction, cancel, context).Document(text);
    }
}
