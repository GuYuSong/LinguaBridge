using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LinguaBridge;

internal static partial class Json
{
    const int MaxDepth = 256;

    /// <summary>For messages between programs.</summary>
    internal static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = MaxDepth
    };

    /// <summary>For files that people edit: comments are fine, a misspelled setting is an error.</summary>
    internal static readonly JsonSerializerOptions Editable = new(Wire)
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static string Write(object? value) => JsonSerializer.Serialize(value, Wire);

    /// <summary>
    /// Half of an emoji. It is left where a program has cut off a text after a number of characters, and .NET fails as soon as
    /// it reads such a string.
    /// </summary>
    [GeneratedRegex(@"(?<=(?<!\\)(?:\\\\)*)(?:\\u[dD][89abAB][0-9a-fA-F]{2}(?!\\u[dD][c-fC-F])"
        + @"|(?<!\\u[dD][89abAB][0-9a-fA-F]{2})\\u[dD][c-fC-F][0-9a-fA-F]{2})", RegexOptions.CultureInvariant)]
    private static partial Regex HalfPair { get; }

    /// <summary>Reads one JSON object. Anything else, including repeated keys, is a <see cref="JsonException"/>.</summary>
    internal static JsonObject Parse(string text)
    {
        if (text.Contains("\\ud", StringComparison.OrdinalIgnoreCase)) text = HalfPair.Replace(text, @"\ufffd");
        return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = MaxDepth, AllowDuplicateProperties = false })
            as JsonObject ?? throw new JsonException();
    }

    internal static JsonObject? TryParse(string text)
    {
        try { return Parse(text); }
        catch (JsonException) { return null; }
    }

    /// <summary>True when the text is itself a JSON object or array.</summary>
    internal static bool IsDocument(string text)
    {
        var body = text.AsSpan().Trim();
        if (body.Length < 2 || (body[0], body[^1]) is not (('{', '}') or ('[', ']'))) return false;
        try
        {
            using var document = JsonDocument.Parse(text);
            return true;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>False as soon as an unfinished text cannot become a JSON object or array any more, whatever follows.</summary>
    internal static bool MayBecomeDocument(string text)
    {
        if (text.AsSpan().TrimStart() is not ['{' or '[', ..]) return false;
        var reader = new Utf8JsonReader(TextFile.Utf8.GetBytes(text), isFinalBlock: false, default);
        try
        {
            while (reader.Read()) { }
            return true;
        }
        catch (JsonException) { return false; }
    }

    internal static string? Text(this JsonNode? node, string name) =>
        node is JsonObject item && item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static bool? Flag(this JsonNode? node, string name) =>
        node is JsonObject item && item[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;
}
