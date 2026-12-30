using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>Claude Code's stream-json format, also spoken by Cage. One process is one chat.</summary>
internal sealed partial class ClaudeAdapter(TextWriter agent, TextWriter client, Originals originals, CancellationToken closing)
    : StreamingAdapter(agent, client, originals, closing)
{
    /// <summary>Claude only tells the real name of the chat with its first message.</summary>
    const string Chat = "claude";

    /// <summary>The questions of the AI that have no answer yet, by the ID of their request.</summary>
    readonly ConcurrentDictionary<string, Inquiry> inquiries = new();

    protected override string ChatOf(JsonObject message) => Chat;

    protected override bool IsInterrupt(JsonObject message) =>
        message.Text("type") == "control_request" && message["request"].Text("subtype") == "interrupt";

    protected override JsonNode? PromptOf(JsonObject message) =>
        message.Text("type") == "user" && !IsSecondary(message) && message["message"].Text("role") == "user" ? message["message"]!["content"] : null;

    protected override void Identify(Turn turn, JsonObject message, string chat) => turn.Prompt = message.Text("uuid");

    /// <summary>There is no reply to a prompt that could carry an error. The process ends, and the client shows this text.</summary>
    protected override Task Reject(JsonObject message, string reason) => throw new BridgeError(reason);

    /// <summary>Messages of subagents, repeated ones and generated ones.</summary>
    static bool IsSecondary(JsonObject message) => message["parent_tool_use_id"] != null
        || message.Flag("isReplay") == true || message.Flag("isSynthetic") == true
        || message.Flag("is_replay") == true || message.Flag("is_synthetic") == true;

    protected override async Task<bool> Handle(JsonObject message)
    {
        var type = message.Text("type");
        await NoteProgress(message, type);
        if (IsSecondary(message)) return false;
        if (type == "prompt_suggestion" && message.Text("suggestion") is { } suggestion && CurrentOptions() is { Enabled: true } options)
        {
            _ = Suggest(message, suggestion, options);
            return true;
        }
        if (!Turns.TryGetValue(Chat, out var turn))
        {
            if (type is not ("stream_event" or "assistant" or "control_request" or "result")) return false;
            turn = Next(Chat) ?? (type is "stream_event" or "assistant" ? Begin(Chat) : null);
            if (turn == null) return false;
        }
        if (message.Text("session_id") is { } session) turn.Chat = session;
        if (type == "result") Turns.TryRemove(Chat, out _);
        if (!turn.Options.Enabled) return false;
        switch (type)
        {
            case "stream_event" when message["event"] is JsonObject part:
                return await HandlePart(turn, message, part);
            case "assistant" when message["message"] is JsonObject content && content.Text("role") == "assistant":
                await turn.FinishAll();
                return await SendIfChanged(message, await TranslateContent(turn, content));
            case "control_request" when message.Text("request_id") is { } id && message["request"] is JsonObject request && request.Text("subtype") == "can_use_tool"
                    && request.Text("tool_name") == "AskUserQuestion" && request["input"] is JsonObject input && input["questions"] is JsonArray questions:
                await turn.FinishAll();
                var inquiry = inquiries[id] = await Inquiry.Show(questions, turn);
                Originals.Add(turn.Chat, turn, inquiry.Text, inquiry.Warning);
                await ToClient.Write(message);
                return true;
            case "result":
                await turn.FinishAll();
                var isAnswer = message.Text("subtype") == "success" && message["structured_output"] == null;
                return await SendIfChanged(message, isAnswer && await TranslateField(turn, message, "result"));
            default:
                return false;
        }
    }

    /// <summary>
    /// Finds out which prompts Claude has taken up. One that is sent during a turn can become a part of it, or end it and get
    /// an answer of its own. Claude repeats a prompt as soon as it begins with it, and lists those of a turn at its end.
    /// </summary>
    async Task NoteProgress(JsonObject message, string? type)
    {
        switch (type)
        {
            case "user" when message.Text("uuid") is { } prompt:
                await TakeUp(prompt);
                break;
            case "result":
                foreach (var prompt in (message["user_message_uuids"] as JsonArray ?? []).OfType<JsonValue>())
                    if (prompt.TryGetValue<string>(out var id)) await TakeUp(id);
                break;
            case "command_lifecycle" when message.Text("state") is "cancelled" or "discarded" or "refused" && message.Text("command_uuid") is { } prompt:
                Withdraw(prompt);
                break;
        }
    }

    /// <summary>
    /// Claude suggests the next prompt after a turn. The user may write something else meanwhile, so nothing waits for its
    /// translation. If it comes too late, Orca never hears of it.
    /// </summary>
    async Task Suggest(JsonObject message, string suggestion, Options options)
    {
        if (await Suggestions.Show(Chat, suggestion, options) is not { } shown) return;
        message["suggestion"] = shown;
        await ToClient.Write(message);
    }

    /// <summary>What Orca puts before the reason why the user has declined something.</summary>
    [GeneratedRegex(@"\AThe user [^\n]{1,80} and said:\n")]
    private static partial Regex BeforeReason { get; }

    protected override async Task<bool> Restore(JsonObject message)
    {
        if (message.Text("type") != "control_response" || message["response"] is not JsonObject response || response.Text("request_id") is not { } id
            || response["response"] is not JsonObject decision) return false;
        if (decision.Text("message") is { } reason && BeforeReason.Match(reason) is { Success: true } before && Turns.TryGetValue(Chat, out var asking))
        {
            decision["message"] = before.Value + await asking.Say(reason[before.Length..]);
            return true;
        }
        if (!inquiries.TryRemove(id, out var inquiry) || decision["updatedInput"] is not JsonObject input) return false;
        input["questions"] = inquiry.Questions;
        if (input["answers"] is JsonObject answers) input["answers"] = await inquiry.Restore(answers);
        return true;
    }

    async Task<bool> HandlePart(Turn turn, JsonObject message, JsonObject part)
    {
        var index = part["index"]?.GetValue<int>() ?? 0;
        switch (part.Text("type"))
        {
            case "content_block_start" when part["content_block"] is JsonObject block && block.Text("type") == "text" && block.Text("text") is { Length: > 0 }:
                await TranslateField(turn, block, "text");
                await ToClient.Write(message);
                return true;
            case "content_block_delta" when part["delta"] is JsonObject delta && delta.Text("type") == "text_delta" && delta.Text("text") != null:
                await Stream(turn, index, message, delta);
                return true;
            case "content_block_stop":
                await turn.Finish(index);
                return false;
            case "message_stop":
                await turn.FinishAll();
                return false;
            default:
                return false;
        }
    }

    static async Task<bool> TranslateContent(Turn turn, JsonObject message)
    {
        if (message["content"] is not JsonArray blocks) return await TranslateField(turn, message, "content");
        var isChanged = false;
        foreach (var block in blocks.OfType<JsonObject>().Where(block => block.Text("type") == "text"))
            isChanged |= await TranslateField(turn, block, "text");
        return isChanged;
    }

    async Task<bool> SendIfChanged(JsonObject message, bool isChanged)
    {
        if (isChanged) await ToClient.Write(message);
        return isChanged;
    }
}
