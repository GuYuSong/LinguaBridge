using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>The Agent Client Protocol, which most clients speak. Every request gets a session of its own.</summary>
internal sealed class AgentProvider : IProviderClient
{
    const int MaxAnswer = 1024 * 1024;

    /// <summary>The error of a client that nobody has signed in to.</summary>
    const string SignInRequired = "-32000";

    /// <summary>The modes in which a client changes nothing, the best one first. One for planning can answer with a plan instead.</summary>
    static readonly string[] ReadOnlyModes = ["ask", "read-only", "plan"];

    readonly ClientKind client;
    readonly string model;
    readonly DeepSeekFolder? deepSeek;
    readonly CursorFolder? cursor;
    readonly ProviderConnection connection;

    /// <summary>The request that ends a session, if the client has one.</summary>
    string? ending;

    internal AgentProvider(ProviderRoute route, string model)
    {
        (client, this.model) = (route.Client, NameFor(route.Client, model));
        if (client == ClientKind.DeepSeek) deepSeek = new();
        var command = Command(route, deepSeek);
        if (client == ClientKind.Cursor) cursor = new(Path.Combine(LocalPath.Profile, ".cursor"), command);
        try { connection = new(command); }
        catch
        {
            RemoveFolders();
            throw;
        }
    }

    internal AgentProvider(ClientKind client, string model, ProviderConnection connection) =>
        (this.client, this.model, this.connection) = (client, NameFor(client, model), connection);

    /// <summary>T3 has a name of its own for the automatic choice of Cursor.</summary>
    static string NameFor(ClientKind client, string model) => client == ClientKind.Cursor && model == "auto" ? "default" : model;

    internal static ProcessStartInfo Command(ProviderRoute route, DeepSeekFolder? deepSeek = null)
    {
        var command = ProviderProcess.Command(route.Program, route.Client switch
        {
            ClientKind.DeepSeek => deepSeek!.Arguments(route.Program),
            ClientKind.Grok => ["agent", "stdio"],
            ClientKind.Cursor => [.. route.Script == null ? (string[])[] : [route.Script], "--disable-auto-update", "acp"],
            _ => ["acp"]
        });
        if (route.Client == ClientKind.DeepSeek) command.Environment["ELECTRON_RUN_AS_NODE"] = "1";
        if (route.Client == ClientKind.Antigravity) command.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"] = "1";
        if (route.AccountFolder != null)
            command.Environment[route.Client == ClientKind.Antigravity ? "ANTIGRAVITY_DATA_DIR" : "GROK_HOME"] = route.AccountFolder;
        return command;
    }

    public bool IsOpen => connection.IsOpen;

    /// <summary>Begins the conversation with a client. Returns what it is able to do.</summary>
    internal static Task<JsonObject> Introduce(ProviderConnection connection, CancellationToken cancel) => connection.Call("initialize", new
    {
        protocolVersion = 1,
        clientCapabilities = new
        {
            fs = new { readTextFile = false, writeTextFile = false }, terminal = false,
            // Cursor otherwise has other names for its models than T3 and Orca, with the effort as a part of them.
            _meta = new { parameterizedModelPicker = true }
        },
        clientInfo = new { name = "lingua-bridge", version = Install.Version }
    }, cancel);

    public async Task Open(CancellationToken cancel)
    {
        var answer = await Introduce(connection, cancel);
        var abilities = answer["agentCapabilities"]?["sessionCapabilities"];
        ending = new[] { "delete", "close" }.FirstOrDefault(name => abilities?[name] != null);
    }

    public async Task<string> Ask(string prompt, CancellationToken cancel)
    {
        var session = await NewSession(cancel);
        var sessionId = session.Text("sessionId") ?? throw new BridgeError("无法启动翻译会话");
        using var conversation = connection.Follow(sessionId);
        try
        {
            await UseReadOnlyMode(session, sessionId, cancel);
            await UseLeastEffort(await UseModel(session, sessionId, cancel), sessionId, cancel);
            return await Answer(conversation, sessionId, ProviderServer.Instructions + "\n" + prompt, cancel);
        }
        catch
        {
            _ = connection.Notify("session/cancel", new { sessionId });
            throw;
        }
        finally { _ = End(sessionId); }
    }

    async Task<JsonObject> NewSession(CancellationToken cancel)
    {
        try { return await connection.Call("session/new", new { cwd = connection.Folder, mcpServers = Array.Empty<object>() }, cancel); }
        catch (ProviderRefusal refusal) when (client == ClientKind.Cursor && refusal.Code == SignInRequired)
        {
            throw new BridgeError(CursorClient.SignInMissing);
        }
    }

    async Task<string> Answer(ProviderConnection.Conversation conversation, string sessionId, string prompt, CancellationToken cancel)
    {
        var asked = connection.Call("session/prompt", new { sessionId, prompt = new[] { new { type = "text", text = prompt } } }, cancel);
        _ = asked.ContinueWith(_ => conversation.End(), TaskScheduler.Default);
        var answer = new StringBuilder();
        await foreach (var (method, parameters) in conversation.Read(cancel))
        {
            if (method != "session/update") continue;
            var update = parameters!["update"];
            var kind = update.Text("sessionUpdate");
            if (kind is "tool_call" or "tool_call_update") throw new BridgeError("翻译请求出现工具调用，已停止");
            if (kind == "agent_message_chunk" && update!["content"] is { } content && content.Text("type") == "text") answer.Append(content.Text("text"));
            if (answer.Length > MaxAnswer) throw new BridgeError("翻译结果过长");
        }
        return (await asked).Text("stopReason") == "end_turn" && answer.Length > 0 ? answer.ToString() : throw new BridgeError("未收到完整译文");
    }

    /// <summary>Ends a session, so that the client neither keeps nor lists it. Nobody waits for that.</summary>
    async Task End(string sessionId)
    {
        if (ending != null) await connection.Call("session/" + ending, new { sessionId }, CancellationToken.None);
        deepSeek?.Forget(sessionId);
    }

    // ---- the settings of a session

    async Task UseReadOnlyMode(JsonObject session, string sessionId, CancellationToken cancel)
    {
        var offered = (session["modes"]?["availableModes"] as JsonArray ?? []).Select(mode => mode.Text("id")).ToList();
        if (ReadOnlyModes.FirstOrDefault(offered.Contains) is { } modeId)
            await connection.Call("session/set_mode", new { sessionId, modeId }, cancel);
    }

    /// <summary>Returns the options as they are for this model.</summary>
    async Task<JsonArray?> UseModel(JsonObject session, string sessionId, CancellationToken cancel)
    {
        var options = session["configOptions"] as JsonArray;
        if (options?.FirstOrDefault(option => option.Text("category") == "model" || option.Text("id") == "model") is { } choice)
            return await Set(options, choice, model, sessionId, cancel);
        if (session["models"].Text("currentModelId") != model) await connection.Call("session/set_model", new { sessionId, modelId = model }, cancel);
        return options;
    }

    async Task UseLeastEffort(JsonArray? options, string sessionId, CancellationToken cancel)
    {
        // Some models have a switch for thinking besides their effort.
        foreach (var choice in (options ?? []).OfType<JsonObject>().Where(option => option.Text("category") == "thought_level"))
        {
            // The values can be arranged in groups.
            var values = (choice["options"] as JsonArray ?? [])
                .SelectMany(entry => entry?["options"] is JsonArray group ? group.AsEnumerable() : [entry]).Select(entry => entry.Text("value"));
            if (ProviderServer.LeastEffort(values) is { } effort) await Set(options, choice, effort, sessionId, cancel);
        }
    }

    async Task<JsonArray?> Set(JsonArray? options, JsonNode choice, string value, string sessionId, CancellationToken cancel)
    {
        if (choice.Text("currentValue") == value) return options;
        var answer = await connection.Call("session/set_config_option", new { sessionId, configId = choice.Text("id"), value }, cancel);
        return answer["configOptions"] as JsonArray ?? options;
    }

    public void Dispose()
    {
        connection.Dispose();
        RemoveFolders();
    }

    void RemoveFolders()
    {
        deepSeek?.Dispose();
        cursor?.Dispose();
    }
}
