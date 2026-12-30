using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace LinguaBridge;

internal static class Json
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

    /// <summary>Reads one JSON object. Anything else, including repeated keys, is a <see cref="JsonException"/>.</summary>
    internal static JsonObject Parse(string text) =>
        JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = MaxDepth, AllowDuplicateProperties = false })
            as JsonObject ?? throw new JsonException();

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

    internal static string? Text(this JsonNode? node, string name) =>
        node is JsonObject item && item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static bool? Flag(this JsonNode? node, string name) =>
        node is JsonObject item && item[name] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;
}
