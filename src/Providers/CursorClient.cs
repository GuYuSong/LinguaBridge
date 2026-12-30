using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// The command line client behind Grok Build in T3, which is still called cursor-agent. T3 itself has it built in. The client
/// has a sign-in of its own: those of the desktop program and of T3 stay with them.
/// </summary>
internal static partial class CursorClient
{
    internal const string SignInMissing = "Grok Build 的命令行客户端尚未登录，请在「模型 → 添加模型」中连接 Grok Build";

    /// <summary>Signing in happens in the browser, and can include a password and a code from another device.</summary>
    static readonly TimeSpan SignInLimit = TimeSpan.FromMinutes(3);

    /// <summary>Such as 2026.11.22-e9042b2, or with a time behind the date. An update that is not finished yet has a longer name.</summary>
    [GeneratedRegex(@"\A(\d{4})\.(\d{1,2})\.(\d{1,2})(?:-(\d\d)-(\d\d)-(\d\d))?-[0-9a-f]+\z")]
    private static partial Regex VersionName { get; }

    internal static ProviderRoute Find() => Find(LocalPath.SearchFolders(Path.Combine(LocalPath.LocalAppData, "cursor-agent"), Path.Combine(LocalPath.Profile, ".local", "bin")));

    /// <summary>
    /// The installer for Windows only adds scripts. They run the newest version with the Node.js that lies beside it. The same
    /// is done here without them, so that no shell stands between the client and its pipes.
    /// </summary>
    internal static ProviderRoute Find(IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            var program = Path.Combine(folder, "cursor-agent.exe");
            if (File.Exists(program)) return new(ClientKind.Cursor, program);
            if (File.Exists(Path.Combine(folder, "cursor-agent.cmd")) && NewestVersion(Path.Combine(folder, "versions")) is { } version)
                return new(ClientKind.Cursor, Path.Combine(version, "node.exe"), Script: Path.Combine(version, "index.js"));
        }
        throw new BridgeError("未找到 Grok Build 的命令行客户端 cursor-agent，安装方法见使用说明");
    }

    static string? NewestVersion(string folder) => !Directory.Exists(folder) ? null : Directory.EnumerateDirectories(folder)
        .Select(path => (Path: path, Name: VersionName.Match(Path.GetFileName(path)))).Where(version => version.Name.Success)
        .OrderByDescending(version => string.Concat(version.Name.Groups.Values.Skip(1).Select(number => number.Value.PadLeft(4, '0'))), StringComparer.Ordinal)
        .Select(version => version.Path).FirstOrDefault(path => File.Exists(Path.Combine(path, "node.exe")) && File.Exists(Path.Combine(path, "index.js")));

    /// <summary>Lists the models of the client. If the user has not signed in to it yet, it first opens their browser for that.</summary>
    internal static async Task<JsonArray> Connect(CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(SignInLimit);
        // The client may be what starts the browser, which must not end together with it.
        using var connection = new ProviderConnection(AgentProvider.Command(Find()), freeDescendants: true);
        try { return await Connect(connection, limit.Token); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new BridgeError("登录没有在 3 分钟内完成，请重试"); }
        catch (ClientEnded) { throw new BridgeError("Grok Build 的命令行客户端意外退出，请重试"); }
    }

    internal static async Task<JsonArray> Connect(ProviderConnection connection, CancellationToken cancel)
    {
        await AgentProvider.Introduce(connection, cancel);
        await connection.Call("authenticate", new { methodId = "cursor_login" }, cancel);
        var answer = await connection.Call("cursor/list_available_models", new { }, cancel);
        return answer["models"] is JsonArray { Count: > 0 } models ? models : throw new BridgeError("Grok Build 没有返回可用的模型，请检查账号和订阅");
    }
}
