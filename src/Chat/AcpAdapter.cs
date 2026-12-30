using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>The Agent Client Protocol, spoken by Antigravity and Grok Build. One process can hold several chats.</summary>
internal sealed class AcpAdapter(TextWriter agent, TextWriter client, Originals originals, CancellationToken closing)
    : StreamingAdapter(agent, client, originals, closing)
{
    protected override string? ChatOf(JsonObject message) => message["params"].Text("sessionId");

    protected override bool IsInterrupt(JsonObject message) => message.Text("method") == "session/cancel";

    protected override JsonNode? PromptOf(JsonObject message) =>
        message["id"] != null && message.Text("method") == "session/prompt" ? message["params"]!["prompt"] : null;

    protected override void Identify(Turn turn, JsonObject message, string chat) => (turn.Chat, turn.Prompt) = (chat, message["id"]!.ToJsonString());

    /// <summary>An internal error. The code -32000 would mean that the user has to sign in, and Orca would say so.</summary>
    protected override Task Reject(JsonObject message, string reason) =>
        ToClient.Write(Json.Write(new { jsonrpc = "2.0", id = message["id"], error = new { code = -32603, message = reason } }));

    protected override async Task<bool> Handle(JsonObject message)
    {
        var method = message.Text("method");
        if (method == null && message["id"]?.ToJsonString() is { } prompt)
        {
            // Antigravity takes a second prompt before it has answered the first one, and either of them can be answered first.
            if (Turns.FirstOrDefault(entry => entry.Value.Prompt == prompt) is { Value: { } ending } answered)
            {
                await ending.FinishAll();
                Turns.TryRemove(answered);
                Next(answered.Key);
            }
            else await TakeUp(prompt);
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
        // Text that came before a thought is also shown before it. An empty thought is only a sign of life.
        if (kind is "tool_call" or "agent_message_chunk" or "plan" || kind == "agent_thought_chunk" && update["content"].Text("text") != "") await turn.FinishAll();
        return false;
    }
}
