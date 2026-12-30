using System.Text;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// File references in a prompt are byte ranges in its UTF-8 text. While the text is translated each one is a marker,
/// afterwards it gets its original text back and its new position.
/// </summary>
internal sealed class PromptReferences
{
    internal const char MarkerStart = '\uE000', MarkerEnd = '\uE001';
    static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    readonly byte[] source;
    readonly List<(JsonObject Range, int Start, int End)> references;

    PromptReferences(string text, IEnumerable<(JsonObject Range, int Start, int End)> references)
    {
        source = Strict.GetBytes(text);
        this.references = references.OrderBy(reference => reference.Start).ToList();
    }

    /// <summary>Reads the references of a text part, or returns null when there are none.</summary>
    internal static PromptReferences? In(JsonObject part, string text)
    {
        if ((part["text_elements"] ?? part["textElements"]) is not JsonArray { Count: > 0 } elements) return null;
        if (HasMarker(text)) throw new BridgeError("无法安全定位引用标记");
        return new(text, elements.Select(element =>
        {
            if (element is not JsonObject item) throw new BridgeError("文件引用格式不正确");
            if ((item["byteRange"] ?? item["byte_range"]) is not JsonObject range) throw new BridgeError("缺少文件引用位置");
            return (range, Position(range, "start"), Position(range, "end"));
        }));
    }

    static int Position(JsonObject range, string name) =>
        range[name] is JsonValue value && value.TryGetValue<int>(out var position) ? position : throw new BridgeError("文件引用位置无效");

    internal static bool HasMarker(string text) => text.AsSpan().ContainsAny(MarkerStart, MarkerEnd);

    static string Marker(int index) => $"{MarkerStart}{index}{MarkerEnd}";

    /// <summary>The text with a marker in place of every reference.</summary>
    internal string Mask()
    {
        var text = new StringBuilder();
        var position = 0;
        for (var i = 0; i < references.Count; i++)
        {
            var (_, start, end) = references[i];
            if (start < position || end < start || end > source.Length) throw new BridgeError("文件引用位置无效");
            text.Append(Strict.GetString(source, position, start - position)).Append(Marker(i));
            position = end;
        }
        return text.Append(Strict.GetString(source, position, source.Length - position)).ToString();
    }

    /// <summary>Puts the references back into the translated text and updates their byte ranges.</summary>
    internal string Restore(string translated)
    {
        var text = new StringBuilder();
        var (position, bytes) = (0, 0);
        for (var i = 0; i < references.Count; i++)
        {
            var (range, start, end) = references[i];
            var marker = Marker(i);
            var at = translated.IndexOf(marker, position, StringComparison.Ordinal);
            if (at < 0) throw new BridgeError("翻译后文件引用丢失或顺序改变");
            text.Append(translated, position, at - position);
            bytes += Strict.GetByteCount(translated.AsSpan(position, at - position));
            range["start"] = bytes;
            text.Append(Strict.GetString(source, start, end - start));
            bytes += end - start;
            range["end"] = bytes;
            position = at + marker.Length;
        }
        return text.Append(translated, position, translated.Length - position).ToString();
    }
}
