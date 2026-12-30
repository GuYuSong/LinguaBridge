using System.Text.Json;

namespace LinguaBridge;

/// <summary>Changes single values in the text of a JSON file. Spacing, order and escapes of everything else stay as they are.</summary>
internal static class JsonText
{
    /// <summary>The position of a value, given by the property names that lead to it, or null when it does not exist.</summary>
    internal static Range? Find(ReadOnlySpan<byte> json, params ReadOnlySpan<string> path)
    {
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = 256 });
        reader.Read();
        foreach (var name in path)
        {
            if (reader.TokenType != JsonTokenType.StartObject) return null;
            while (true)
            {
                reader.Read();
                if (reader.TokenType == JsonTokenType.EndObject) return null;
                var isMatch = reader.ValueTextEquals(name);
                reader.Read();
                if (isMatch) break;
                reader.Skip();
            }
        }
        var start = (int)reader.TokenStartIndex;
        reader.Skip();
        return start..(int)reader.BytesConsumed;
    }

    internal static byte[] Replace(byte[] json, Range place, string value) =>
        [.. json[..place.Start], .. TextFile.Utf8.GetBytes(value), .. json[place.End..]];
}
