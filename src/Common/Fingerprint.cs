using System.Security.Cryptography;

namespace LinguaBridge;

/// <summary>Short stable identifiers. Saved settings, cache files and running services depend on these exact values.</summary>
internal static class Fingerprint
{
    internal static string OfText(string text, int length = 24) =>
        Convert.ToHexString(SHA256.HashData(TextFile.Utf8.GetBytes(text)))[..length];

    internal static string Of(object value, int length = 24) => OfText(Json.Write(value), length);
}
