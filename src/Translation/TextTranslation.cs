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
            if (direction.IsPrompt && TextPatterns.DiffComment.Match(line) is { Success: true } comment)
            {
                pieces.Add(Comment(comment));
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

    /// <summary>The words of a comment are the user's own, although they are in quotes.</summary>
    async Task<string> Comment(Match comment)
    {
        var words = Regex.Replace(comment.Groups["words"].Value, @"\\(.)",
            escaped => escaped.Value[1] switch { 'n' => "\n", 'r' => "\r", var sign => sign.ToString() });
        var translated = (await Document(words)).Replace(@"\", @"\\").Replace("\"", "\\\"").Replace("\r", @"\r").Replace("\n", @"\n");
        return comment.Groups["before"].Value + translated + comment.Groups["after"].Value;
    }

    /// <summary>Translates the text of one line, table cell or emphasized passage.</summary>
    async Task<string> Inline(string text, int nesting = 0)
    {
        var body = text.Trim();
        if (body.Length == 0 || !direction.AppliesTo(body)) return text;

        var hidden = new List<Task<string>>();
        var masked = Mask(body, hidden, nesting);
        // Both parts are sent at the same time, because a provider's model answers them together.
        var translating = direction.AppliesTo(WithoutTokens(masked)) ? Segments(masked) : Task.FromResult(masked);
        var originals = await Task.WhenAll(hidden);
        var translated = Unmask(masked, await translating, originals);
        if (translated == null && originals.Length > 0)
            translated = await WithNumbers(masked, originals) ?? await BetweenTokens(masked, originals);
        if (translated == null && !direction.IsAnswer) throw new BridgeError("翻译服务产生了额外的引用");
        return translated == null ? text : WithPaddingOf(text, translated);
    }

    /// <summary>Puts tokens in place of everything that stays as it is.</summary>
    string Mask(string text, List<Task<string>> hidden, int nesting) =>
        TextPatterns.Protected.Replace(text, match => Hide(match, hidden, nesting));

    /// <summary>Replaces a protected passage by the next token. The visible text of links and emphasis is translated separately.</summary>
    string Hide(Match match, List<Task<string>> hidden, int nesting)
    {
        var value = match.Value;
        if (match.Groups["readable"] is { Success: true } readable && nesting < MaxNesting)
            return Token(Readable(value, readable.Index - match.Index, readable.Length, nesting + 1));
        if (match.Groups["amount"].Success)
            return Amount.Rewrite(match, target) is { } rewritten ? Keep(rewritten) + (match.Groups["next"].Success ? " " : "")
                : TextPatterns.Number.Replace(value, number => Keep(number.Value));
        if (match.Groups["file"] is { Success: true } file) return Mask(match.Groups["before"].Value, hidden, nesting) + Keep(file.Value);
        if (!match.Groups["path"].Success) return Keep(value);
        var end = EndOfPath(value);
        return Keep(value[..end]) + Mask(value[end..], hidden, nesting);

        string Keep(string original) => Token(Task.FromResult(original));

        string Token(Task<string> original)
        {
            hidden.Add(original);
            return $"[X{hidden.Count}]";
        }
    }

    async Task<string> Readable(string value, int start, int length, int nesting) =>
        value[..start] + await Inline(value.Substring(start, length), nesting) + value[(start + length)..];

    /// <summary>The end of a path, address, variable or account name, without following text that no space separates and without the sign that ends its sentence.</summary>
    static int EndOfPath(string value)
    {
        var end = value.Length;
        if (TextPatterns.ForeignLetter.Match(value) is { Success: true } foreign)
        {
            // Names of folders can be in any language too, so that it helps to look whether they exist.
            if (value.AsSpan().ContainsAny('/', '\\'))
                end = LocalPath.ExistingPart(value, foreign.Index) ?? (TextPatterns.EndOfPath.Match(value) is { Success: true } boundary ? boundary.Index : end);
            else if (foreign.Index > 1) end = foreign.Index;
        }
        return end > 2 && value[end - 1] is '.' or ',' or ';' or ':' or '!' or '?' && value[end - 2] is not ('.' or '/') ? end - 1 : end;
    }

    /// <summary>
    /// Puts the originals back in place of their tokens. Null unless every token has come back exactly once. "X 的 Y" may rightly
    /// become "Y in X", so names can change places, but file references keep their order because their positions are looked up one
    /// after the other.
    /// </summary>
    static string? Unmask(string masked, string translated, string[] originals)
    {
        var found = TextPatterns.Token.Matches(translated).Select(IndexOf).ToArray();
        return found.Order().SequenceEqual(TextPatterns.Token.Matches(masked).Select(IndexOf).Order())
            && found.Where(IsReference).SequenceEqual(found.Where(IsReference).Order())
            ? TextPatterns.Token.Replace(translated, token => originals[IndexOf(token)]) : null;

        bool IsReference(int index) => originals[index].Contains(PromptReferences.MarkerStart);
    }

    /// <summary>
    /// The second attempt when the model loses a token. Now it reads the numbers, whose values are compared in any case. Null if
    /// that does not help.
    /// </summary>
    async Task<string?> WithNumbers(string masked, string[] originals)
    {
        var text = TextPatterns.Token.Replace(masked, token => IsNumber(originals[IndexOf(token)]) ? originals[IndexOf(token)] : token.Value);
        if (text == masked) return null;
        try { return await Segments(text) is var translated && translated != text ? Unmask(text, translated, originals) : null; }
        catch (BridgeError) { return null; }

        static bool IsNumber(string original) => !original.AsSpan().ContainsAnyExcept("0123456789.,%+-/");
    }

    /// <summary>The last resort: only the text between the tokens is translated.</summary>
    async Task<string> BetweenTokens(string masked, string[] originals)
    {
        var result = new StringBuilder();
        var position = 0;
        foreach (Match token in TextPatterns.Token.Matches(masked))
        {
            var original = originals[IndexOf(token)];
            await Add(masked[position..token.Index], original);
            result.Append(original);
            position = token.Index + token.Length;
        }
        await Add(masked[position..], "");
        return result.ToString();

        // Where Chinese has no space between a word and a name or number, most other languages need one.
        async Task Add(string text, string next)
        {
            var translated = await Plain(text);
            var needsSpace = translated != text && !target.IsCompact;
            if (needsSpace && result.Length > 0 && AreWords(result[^1], translated[0])) result.Append(' ');
            result.Append(translated);
            if (needsSpace && next.Length > 0 && AreWords(translated[^1], next[0])) result.Append(' ');
        }

        static bool AreWords(char left, char right) => char.IsLetterOrDigit(left) && char.IsLetterOrDigit(right);
    }

    async Task<string> Plain(string text)
    {
        if (!direction.AppliesTo(text)) return text;
        var translated = await Segments(text.Trim());
        if (TextPatterns.Token.IsMatch(translated)) return direction.IsAnswer ? text : throw new BridgeError("翻译服务产生了额外的引用");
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
