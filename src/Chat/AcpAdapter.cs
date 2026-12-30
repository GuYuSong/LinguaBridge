using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>The Agent Client Protocol, spoken by Antigravity and Grok Build. One process can hold several chats.</summary>
internal sealed class AcpAdapter(TextWriter agent, TextWriter client, Originals originals, CancellationToken closing)
    : StreamingAdapter(agent, client, originals, closing)
{
    /// <summary>The chat of every prompt that has not been answered yet, by request ID.</summary>
    readonly ConcurrentDictionary<string, string> prompts = new();

    protected override string? ChatOf(JsonObject message) => message["params"].Text("sessionId");

    protected override bool IsInterrupt(JsonObject message) => message.Text("method") == "session/cancel";

    protected override JsonNode? PromptOf(JsonObject message) =>
        message["id"] != null && message.Text("method") == "session/prompt" ? message["params"]!["prompt"] : null;

    protected override void Accept(JsonObject message, string chat)
    {
        prompts[message["id"]!.ToJsonString()] = chat;
        Turns[chat].Chat = chat;
    }

    protected override Task Reject(JsonObject message, string reason) =>
        ToClient.Write(Json.Write(new { jsonrpc = "2.0", id = message["id"], error = new { code = -32000, message = reason } }));

    protected override async Task<bool> Handle(JsonObject message)
    {
        var method = message.Text("method");
        if (method == null && message["id"] is { } id && prompts.TryRemove(id.ToJsonString(), out var answered) && Turns.TryRemove(answered, out var ending))
        {
            await ending.FinishAll();
            return false;
        }
        if (method != "session/update" || ChatOf(message) is not { } chat || !Turns.TryGetValue(chat, out var turn) || !turn.Options.Enabled
            || message["params"]!["update"] is not JsonObject update) return false;
        var kind = update.Text("sessionUpdate");
        if (kind == "agent_message_chunk" && update["content"] is JsonObject content && content.Text("type") == "text" && content.Text("text") != null)
        {
            await Stream(turn, 0, message, content);
            return true;
        }
        if (kind is "tool_call" or "agent_message_chunk" or "plan") await turn.FinishAll();
        return false;
    }
}
