using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// Takes the place of the translation model, behind the same interface as an external one. Its answers are predictable, so that
/// a test can tell what was translated, and what the model got to see.
/// </summary>
internal sealed partial class FakeModel : IDisposable
{
    readonly HttpListener listener = new();
    readonly ConcurrentQueue<string> seen = new();

    internal string Address { get; } = $"http://127.0.0.1:{Loopback.FreePort()}/";

    /// <summary>Exact translations. Everything else is translated by rule.</summary>
    internal ConcurrentDictionary<string, string> Known { get; } = new();

    /// <summary>The texts it was asked to translate since the last <see cref="Reset"/>, in the order of their arrival.</summary>
    internal IReadOnlyCollection<string> Seen => seen;

    internal FakeModel()
    {
        listener.Prefixes.Add(Address);
        listener.Start();
        _ = Serve();
    }

    internal void Reset()
    {
        Known.Clear();
        seen.Clear();
    }

    async Task Serve()
    {
        try { while (true) _ = Answer(await listener.GetContextAsync()); }
        catch (Exception error) when (error is HttpListenerException or ObjectDisposedException) { /* The tests have ended. */ }
    }

    async Task Answer(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
        var request = JsonNode.Parse(await reader.ReadToEndAsync())!;
        var prompt = (string)request["messages"]![0]!["content"]!;
        var text = prompt[(prompt.LastIndexOf("：\n", StringComparison.Ordinal) + 2)..];
        seen.Enqueue(text);
        var translation = Known.GetValueOrDefault(text) ?? (prompt.Contains("英语，注意") ? InEnglish(text) : InChinese(text));
        var choice = new JsonObject { ["finish_reason"] = "stop", ["message"] = new JsonObject { ["content"] = translation } };
        context.Response.ContentType = "application/json";
        context.Response.Close(Encoding.UTF8.GetBytes(new JsonObject { ["choices"] = new JsonArray(choice) }.ToJsonString()), willBlock: false);
    }

    [GeneratedRegex(@"[\u3400-\u9fff]+")]
    private static partial Regex ChineseWords { get; }

    [GeneratedRegex(@"\[X\d+\]|[A-Za-z]+")]
    private static partial Regex TokenOrWord { get; }

    /// <summary>A run of Chinese becomes "en" and its length. Only a prohibition is recognizable, because the program looks for it.</summary>
    static string InEnglish(string text) =>
        ChineseWords.Replace(Regex.Replace(text, "不要|禁止|别", " do not "), words => $" en{words.Length} ").Replace("。", ". ").Replace("，", ", ").Trim();

    /// <summary>Every English word becomes two Chinese signs, always the same ones for the same word.</summary>
    internal static string InChinese(string text) =>
        TokenOrWord.Replace(text, match => match.Value.StartsWith('[') ? match.Value : "译" + (char)(0x4e00 + match.Value.Aggregate(7, (hash, letter) => (hash * 31 + letter) % 3001)));

    public void Dispose() => listener.Close();
}
