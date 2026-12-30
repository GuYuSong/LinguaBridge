using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Codex app-server. Every request gets a temporary thread without tools, instructions or a project.</summary>
internal sealed class CodexProvider : IProviderClient
{
    readonly string model;
    readonly ProviderConnection connection;
    string? effort;

    internal CodexProvider(ProviderRoute route, string model)
    {
        this.model = model;
        var command = ProviderProcess.Command(route.Program,
        [
            "app-server", "--listen", "stdio://", "-c", "features.connectors=false", "-c", "features.plugins=false",
            "-c", "features.apps=false", "-c", "features.codex_hooks=false", "-c", "features.hooks=false",
            "-c", "web_search=\"disabled\"", "-c", "mcp_servers={}", "-c", "analytics.enabled=false"
        ]);
        if (route.AccountFolder != null) command.Environment["CODEX_HOME"] = route.AccountFolder;
        connection = new(command);
    }

    public bool IsOpen => connection.IsOpen;

    public async Task Open(CancellationToken cancel)
    {
        await connection.Call("initialize", new
        {
            clientInfo = new { name = "linguabridge_translation", title = Install.Product, version = Install.Version },
            capabilities = new { experimentalApi = true }
        }, cancel);
        await connection.Notify("initialized", new { });
        effort = await FindLeastEffort(cancel);
    }

    /// <summary>Without this, the effort from the user's configuration would count, which is meant for programming.</summary>
    async Task<string> FindLeastEffort(CancellationToken cancel)
    {
        const string common = "low";
        JsonObject answer;
        try { answer = await connection.Call("model/list", new { includeHidden = true, limit = 200 }, cancel); }
        catch (BridgeError) { return common; } // Older versions list fewer models, or none.
        var offered = (answer["data"] as JsonArray)?.FirstOrDefault(entry => entry.Text("model") == model)?["supportedReasoningEfforts"] as JsonArray;
        var efforts = offered?.Select(entry => entry.Text("reasoningEffort")).ToList() ?? [];
        return ProviderServer.LeastEffort(efforts) ?? efforts.FirstOrDefault() ?? common;
    }

    public async Task<string> Ask(string prompt, CancellationToken cancel)
    {
        var started = await connection.Call("thread/start", new
        {
            model, cwd = connection.Folder, approvalPolicy = "never", sandbox = "read-only", ephemeral = true, allowProviderModelFallback = false,
            isolatedDynamicTools = true, dynamicTools = Array.Empty<object>(), environments = Array.Empty<object>(),
            baseInstructions = ProviderServer.Instructions, developerInstructions = ""
        }, cancel);
        var threadId = started["thread"].Text("id");
        if (threadId == null || started.Text("model") != model) throw new BridgeError("Codex 没有使用所选模型，已停止翻译");

        using var conversation = connection.Follow(threadId);
        string? turnId = null;
        try
        {
            var turn = await connection.Call("turn/start", new
            {
                threadId, effort, input = new[] { new { type = "text", text = prompt, text_elements = Array.Empty<object>() } }
            }, cancel);
            turnId = turn["turn"].Text("id");
            return await Answer(conversation, cancel);
        }
        catch
        {
            if (turnId != null) _ = connection.Call("turn/interrupt", new { threadId, turnId }, CancellationToken.None);
            throw;
        }
        finally { _ = connection.Call("thread/unsubscribe", new { threadId }, CancellationToken.None); } // Codex then forgets it.
    }

    static async Task<string> Answer(ProviderConnection.Conversation conversation, CancellationToken cancel)
    {
        string? answer = null;
        await foreach (var (method, parameters) in conversation.Read(cancel))
            switch (method)
            {
                case "model/rerouted":
                    throw new BridgeError("Codex 切换了模型，已停止翻译");
                case "item/completed" when parameters!["item"] is { } item && item.Text("type") == "agentMessage" && item.Text("phase") != "commentary":
                    answer = item.Text("text");
                    break;
                case "turn/completed":
                    var turn = parameters!["turn"];
                    if (turn.Text("status") != "completed") throw ProviderServer.Refusal(turn?["error"].Text("message"));
                    return answer ?? throw new BridgeError("Codex 未返回译文");
            }
        throw new ClientEnded();
    }

    public void Dispose() => connection.Dispose();
}
