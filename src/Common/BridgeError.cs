using System.Text.Json;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>A failure whose message is written for the user.</summary>
internal class BridgeError(string message) : Exception(message)
{
    /// <summary>One readable sentence for any failure. Unexpected ones only show their type, never internal text.</summary>
    internal static string Describe(Exception error) => error switch
    {
        BridgeError => error.Message,
        OperationCanceledException => "翻译超时或已取消",
        HttpRequestException { StatusCode: { } status } => $"翻译服务返回 HTTP {(int)status}",
        HttpRequestException => "无法连接翻译服务，请检查服务地址与网络",
        UnauthorizedAccessException => "文件访问被拒绝",
        JsonException => "JSON 格式不正确",
        RegexMatchTimeoutException => "电脑繁忙，文本处理超时，请重试",
        _ => $"处理失败 ({error.GetType().Name})"
    };
}
