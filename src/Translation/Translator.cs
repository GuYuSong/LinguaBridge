using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Translates Markdown with the settings of one conversation turn.</summary>
internal sealed class Translator(Options options)
{
    const int MaxLength = 1_000_000;

    internal Options Options => options;

    internal Task<string> TranslatePrompt(string text, CancellationToken cancel) => Translate(text, options.Languages.ToAi, cancel);

    internal Task<string> TranslateReply(string text, CancellationToken cancel) => Translate(text, options.Languages.ToMe, cancel);

    internal Task<string> TranslateInto(string languageCode, string text, CancellationToken cancel) =>
        Translate(text, new Direction(Language.Get(languageCode)), cancel);

    /// <summary>Translates the text of one prompt part and moves its file references to their new positions.</summary>
    internal async Task<string> TranslatePart(JsonObject part, CancellationToken cancel)
    {
        var text = part.Text("text")!;
        if (!options.Languages.ToAi.AppliesTo(text)) return text;
        return PromptReferences.In(part, text) is { } references
            ? references.Restore(await TranslatePrompt(references.Mask(), cancel))
            : await TranslatePrompt(text, cancel);
    }

    async Task<string> Translate(string text, Direction direction, CancellationToken cancel)
    {
        if (!direction.AppliesTo(text) || Json.IsDocument(text)) return text;
        if (text.Length > MaxLength) throw new BridgeError("文本过长，请拆分为多条消息");
        return await new TextTranslation(options, direction, cancel).Document(text);
    }
}
