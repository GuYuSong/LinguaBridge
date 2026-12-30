using System.Net.Http.Headers;
using System.Text.Json;

namespace LinguaBridge;

/// <summary>One prompt for the model. Also the message format between a client and the engine process.</summary>
/// <param name="Prompt">The complete instruction including the text.</param>
/// <param name="MaxTokens">An upper limit against runaway output, not an expected length.</param>
/// <param name="TraditionalMongolian">Restrict the output to that script. The default model otherwise mixes in others.</param>
internal sealed record ModelQuery(string Prompt, int MaxTokens, bool TraditionalMongolian = false)
{
    internal const int TokenLimit = 4096;
}

/// <summary>The OpenAI-compatible interface that both llama-server and external services speak.</summary>
internal static class ChatCompletions
{
    // Mongolian letters plus spaces, punctuation and the ASCII characters that placeholders need.
    const string MongolianGrammar =
        @"root ::= [\u0020-\u007e\u00a0\u1800-\u18af\u2000-\u206f\u3000-\u303f\ufe10-\ufe4f\uff01-\uff65]+";

    static readonly HttpClient Loopback = NewClient(useProxy: false);
    static readonly HttpClient Remote = NewClient(useProxy: true);

    static HttpClient NewClient(bool useProxy) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = useProxy,
        PooledConnectionLifetime = TimeSpan.FromMinutes(3),
        ConnectTimeout = TimeSpan.FromSeconds(10),
        MaxConnectionsPerServer = 4
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 4_194_304
    };

    internal static Task<HttpResponseMessage> Send(HttpRequestMessage request, string? key, CancellationToken cancel)
    {
        if (!string.IsNullOrEmpty(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return (request.RequestUri!.IsLoopback ? Loopback : Remote).SendAsync(request, cancel);
    }

    internal static async Task<string> Complete(Uri url, string model, string? key, ModelQuery query, CancellationToken cancel)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = new[] { new { role = "user", content = query.Prompt } },
            ["max_tokens"] = query.MaxTokens,
            ["temperature"] = 0,
            ["stream"] = false
        };
        if (query.TraditionalMongolian) body["grammar"] = MongolianGrammar;
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(Json.Write(body), TextFile.Utf8, "application/json")
        };
        using var response = await Send(request, key, cancel);
        response.EnsureSuccessStatusCode();

        using var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
        var choice = answer.RootElement.GetProperty("choices")[0];
        if (choice.TryGetProperty("finish_reason", out var reason) && reason.GetString() is "length" or "content_filter")
            throw new BridgeError("翻译结果不完整");
        var text = choice.GetProperty("message").GetProperty("content").GetString()?.Trim();
        if (string.IsNullOrEmpty(text) || text.Contains("<think>", StringComparison.OrdinalIgnoreCase))
            throw new BridgeError("翻译服务返回空白或附加内容，请使用非思考翻译模型");
        return text;
    }
}
