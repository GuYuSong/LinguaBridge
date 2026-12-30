using System.Text;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// One text on its way through the model. It is taken apart into lines, translatable pieces and segments of a
/// suitable length. Code, names and links never reach the model: a token such as [X1] takes their place.
/// </summary>
/// <param name="context">What the text belongs to, see <see cref="SegmentTranslator.Translate"/>.</param>
internal sealed class TextTranslation(SegmentTranslator model, Direction direction, CancellationToken cancel, string context = "")
{
    const int MaxPieces = 16_000, MaxNesting = 6;

    readonly Language target = direction.Target;

    internal async Task<string> Document(string text)
    {
        var pieces = new List<Task<string>>();
        var fence = new CodeFence();
        foreach (Match match in TextPatterns.Line.Matches(text))
        {
            cancel.ThrowIfCancellationRequested();
            var line = match.Value;
            if (fence.Accept(line) || !IsProse(line))
            {
                pieces.Add(Task.FromResult(line));
                continue;
            }
            var trimmed = line.Trim();
            var start = line.Length - line.TrimStart().Length + TextPatterns.LinePrefix.Match(trimmed).Length;
            if (start > 0) pieces.Add(Task.FromResult(line[..start]));
            var isTableRow = trimmed.StartsWith('|') && trimmed.EndsWith('|');
            string[] cells = isTableRow ? TextPatterns.TableBorder.Split(line[start..]) : [line[start..]];
            pieces.AddRange(cells.Select(cell => Inline(cell)));
            if (pieces.Count > MaxPieces) throw new BridgeError("消息行数过多，请拆分后重试");
        }
        return string.Concat(await Task.WhenAll(pieces));
    }

    bool IsProse(string line)
    {
        var text = line.Trim();
        return text.Length > 0 && direction.AppliesTo(line) && !TextPatterns.CodeLine.IsMatch(text)
            && !(TextPatterns.CommandLine.IsMatch(text) && !TextPatterns.ProseAfterCommand.IsMatch(text)) && !Json.IsDocument(text);
    }

    /// <summary>Translates the text of one line, table cell or emphasized passage.</summary>
    async Task<string> Inline(string text, int nesting = 0)
    {
        var body = text.Trim();
        if (body.Length == 0 || !direction.AppliesTo(body)) return text;

        var hidden = new List<Task<string>>();
        var masked = TextPatterns.Protected.Replace(body, match => Hide(match, hidden, nesting));
        // Both parts are sent at the same time, because a provider's model answers them together.
        var translating = direction.AppliesTo(WithoutTokens(masked)) ? Segments(masked) : Task.FromResult(masked);
        var originals = await Task.WhenAll(hidden);
        var translated = await translating;
        if (KeepsTokens(translated, originals))
            translated = TextPatterns.Token.Replace(translated, token => originals[IndexOf(token)]);
        else if (originals.Length > 0)
            translated = await BetweenTokens(masked, originals);
        else
            throw new BridgeError("翻译服务产生了额外的引用");
        return WithPaddingOf(text, translated);
    }

    /// <summary>Replaces a protected passage by the next token. The visible text of links and emphasis is translated separately.</summary>
    string Hide(Match match, List<Task<string>> hidden, int nesting)
    {
        var value = match.Value;
        var readable = match.Groups["readable"];
        var rest = "";
        if (readable.Success && nesting < MaxNesting)
            hidden.Add(Readable(value, readable.Index - match.Index, readable.Length, nesting + 1));
        else
        {
            if (value.AsSpan().ContainsAny('\\', '/') && value[0] is not ('`' or '<' or '"' or '“' or '「'))
                (value, rest) = SplitPath(value);
            hidden.Add(Task.FromResult(value));
        }
        return $"[X{hidden.Count}]{rest}";
    }

    async Task<string> Readable(string value, int start, int length, int nesting) =>
        value[..start] + await Inline(value.Substring(start, length), nesting) + value[(start + length)..];

    /// <summary>Separates a path from following text that is written without a space, and from the period of its sentence.</summary>
    static (string Path, string Following) SplitPath(string value)
    {
        var rest = "";
        if (TextPatterns.FileNameEnd.Match(value) is { Success: true } extension)
        {
            var end = extension.Index + extension.Length;
            (value, rest) = (value[..end], value[end..]);
        }
        return value.Length > 2 && value.EndsWith('.') && !value.EndsWith("..", StringComparison.Ordinal)
            ? (value[..^1], "." + rest)
            : (value, rest);
    }

    /// <summary>
    /// Every token has to come back exactly once. "X 的 Y" may rightly become "Y in X", so names can change places,
    /// but file references keep their order because their positions are looked up one after the other.
    /// </summary>
    static bool KeepsTokens(string translated, string[] originals)
    {
        var found = TextPatterns.Token.Matches(translated).Select(IndexOf).ToArray();
        return found.Order().SequenceEqual(Enumerable.Range(0, originals.Length))
            && found.Where(IsReference).SequenceEqual(found.Where(IsReference).Order());

        bool IsReference(int index) => originals[index].Contains(PromptReferences.MarkerStart);
    }

    /// <summary>The fallback when the model loses a token: only the text between them is translated.</summary>
    async Task<string> BetweenTokens(string masked, string[] originals)
    {
        var result = new StringBuilder();
        var position = 0;
        foreach (Match token in TextPatterns.Token.Matches(masked))
        {
            result.Append(await Plain(masked[position..token.Index])).Append(originals[IndexOf(token)]);
            position = token.Index + token.Length;
        }
        return result.Append(await Plain(masked[position..])).ToString();
    }

    async Task<string> Plain(string text)
    {
        if (!direction.AppliesTo(text)) return text;
        var translated = await Segments(text.Trim());
        if (TextPatterns.Token.IsMatch(translated)) throw new BridgeError("翻译服务产生了额外的引用");
        return WithPaddingOf(text, translated);
    }

    async Task<string> Segments(string text)
    {
        var result = new StringBuilder();
        for (var start = 0; start < text.Length;)
        {
            var end = SegmentEnd(text, start);
            var section = text[start..end];
            var body = section.Trim();
            if (direction.AppliesTo(WithoutTokens(body)))
            {
                var translated = await model.Translate(body, context);
                // Chinese has no space after its punctuation, but the next translated sentence may need one.
                if (end < text.Length && !target.IsCompact && !section.EndsWith(' ')) translated += ' ';
                section = WithPaddingOf(section, translated);
            }
            result.Append(section);
            start = end;
        }
        return result.ToString();
    }

    /// <summary>Ends a long segment after a sentence, clause or word, and never inside a token or a surrogate pair.</summary>
    int SegmentEnd(string text, int start)
    {
        var limit = direction.IsPrompt || direction.Source is { IsCompact: true } || TextPatterns.Han.IsMatch(text) ? 800 : 1600;
        if (text.Length - start <= limit) return text.Length;
        var stop = text.LastIndexOfAny(['。', '！', '？', '；', '.', '!', '?', ';', '，', ',', ' '], start + limit - 1, limit / 2);
        var end = stop >= 0 ? stop + 1 : start + limit;
        if (char.IsLowSurrogate(text[end])) end--;
        var token = text.LastIndexOf("[X", end - 1, Math.Min(end, 12), StringComparison.Ordinal);
        return token > start && !text.AsSpan(token, end - token).Contains(']') ? token : end;
    }

    static int IndexOf(Match token) => int.TryParse(token.Groups[1].Value, out var number) ? number - 1 : -1;

    static string WithoutTokens(string text) => TextPatterns.Token.Replace(text, "");

    static string WithPaddingOf(string original, string body) =>
        original[..(original.Length - original.TrimStart().Length)] + body + original[original.TrimEnd().Length..];
}
