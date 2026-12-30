using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// The common part of the adapters for Claude and for the Agent Client Protocol. Only prompts, answers and what the AI asks
/// or suggests are translated. Tools, permissions, thoughts, history and subagents pass through unchanged.
/// </summary>
internal abstract class StreamingAdapter(TextWriter agent, TextWriter client, Originals originals, CancellationToken closing)
    : ChatAdapter(agent, client, originals)
{
    const string Reminder = "<system-reminder>";

    /// <summary>
    /// The end of a request with which Orca itself asks for the next prompt of a chat. It contains the chat as it was shown, so
    /// the answer is in the user's language already. Orca does not wait long enough to have all of that translated.
    /// </summary>
    const string Prediction = "Predicted next user message:";

    /// <summary>The latest turn of every open chat.</summary>
    protected ConcurrentDictionary<string, Turn> Turns { get; } = new();

    protected Suggestions Suggestions { get; } = new(closing);

    /// <summary>Stops the translation of a prompt. There is only one at a time.</summary>
    volatile CancellationTokenSource? translating;

    protected sealed class Turn(Options options, Originals originals, CancellationToken closing) : ChatTurn(options, closing)
    {
        const int MaxFinished = 128, MaxLength = 500_000;

        readonly Dictionary<int, ReplyStream> streams = [];
        readonly Dictionary<string, string> finished = [];

        /// <summary>The name Orca knows this chat by.</summary>
        internal string Chat { get; set; } = "";

        internal async Task Add(int stream, string delta, Func<string, Task> send)
        {
            if (!streams.TryGetValue(stream, out var reply)) streams[stream] = reply = new(Translator);
            await reply.Add(delta, send, Stopped);
        }

        internal async Task Finish(int stream)
        {
            if (!streams.Remove(stream, out var reply)) return;
            await reply.Finish(Stopped);
            Remember(reply.Source, reply.Display, reply.Warning);
        }

        internal async Task FinishAll()
        {
            foreach (var stream in streams.Keys.ToArray()) await Finish(stream);
        }

        /// <summary>Translates a complete text. The tools repeat an answer after streaming it, which then costs nothing.</summary>
        internal async Task<string> Translate(string text)
        {
            if (finished.TryGetValue(text, out var known)) return known;
            var reply = new ReplyStream(Translator);
            var display = await reply.Finish(text, Stopped);
            Remember(text, display, reply.Warning);
            return display;
        }

        void Remember(string text, string display, string? warning)
        {
            originals.Add(Chat, this, text, warning);
            if (finished.Count < MaxFinished && text.Length < MaxLength) finished[text] = display;
        }
    }

    /// <summary>Begins a turn that nobody has asked for.</summary>
    protected Turn Begin(string chat)
    {
        Suggestions.Drop(chat);
        return Turns[chat] = new(CurrentOptions(), Originals, closing);
    }

    /// <summary>The chat a client message belongs to.</summary>
    protected abstract string? ChatOf(JsonObject message);

    protected abstract bool IsInterrupt(JsonObject message);

    /// <summary>The content of a prompt, or null for every other message.</summary>
    protected abstract JsonNode? PromptOf(JsonObject message);

    /// <summary>Called when a prompt is about to be sent.</summary>
    protected virtual void Accept(JsonObject message, string chat) { }

    /// <summary>Tells the client that its prompt has not been sent.</summary>
    protected abstract Task Reject(JsonObject message, string reason);

    /// <summary>Handles a message of the tool. Returns false when the original line is to be passed on.</summary>
    protected abstract Task<bool> Handle(JsonObject message);

    /// <summary>Puts the AI's own words back into the answer to its questions. Returns false for every other message.</summary>
    protected virtual Task<bool> Restore(JsonObject message) => Task.FromResult(false);

    internal override async Task ReadClient(TextReader input)
    {
        while (await input.ReadLineAsync(closing) is { } line)
        {
            var message = Json.TryParse(line);
            if (message != null && await Restore(message))
            {
                await ToAgent.Write(message);
                continue;
            }
            var chat = message == null ? null : ChatOf(message);
            if (chat != null && IsInterrupt(message!) && Turns.TryGetValue(chat, out var running)) running.Stop();
            var prompt = chat == null ? null : PromptOf(message!);
            if (prompt == null || prompt is JsonArray list && list.Any(part => part.Text("type") is "tool_result" or "tool_use" or "thinking"))
            {
                await ToAgent.Write(line);
                continue;
            }
            Suggestions.Drop(chat!);
            Turn turn;
            bool isChanged;
            try { (turn, isChanged) = await TranslatePrompt(chat!, prompt); }
            catch (Exception error)
            {
                if (!IsTurnedOff())
                {
                    await Reject(message!, NotSent + BridgeError.Describe(error));
                    continue;
                }
                (turn, isChanged) = (new(SettingsStore.Load(), Originals, closing), false);
            }
            Turns[chat!] = turn;
            Accept(message!, chat!);
            await (isChanged ? ToAgent.Write(message!) : ToAgent.Write(line));
        }
    }

    async Task<(Turn Turn, bool IsChanged)> TranslatePrompt(string chat, JsonNode prompt)
    {
        // The content is either a plain string or a list of parts.
        var plain = prompt is JsonValue value && value.TryGetValue<string>(out var text) ? new JsonObject { ["text"] = text } : null;
        List<JsonObject> parts = plain != null ? [plain]
            : (prompt as JsonArray)?.OfType<JsonObject>().Where(part => part.Text("type") == "text" && part.Text("text") != null).ToList() ?? [];
        var options = SettingsStore.Load();
        // Commands of the tool and messages the client generates by itself are not the user's words.
        if (parts.FirstOrDefault().Text("text") is { } first && (first.TrimStart().StartsWith('/')
                || first.StartsWith(Reminder, StringComparison.Ordinal) || first.EndsWith(Prediction, StringComparison.Ordinal)))
            options = options with { Mode = "off" };
        var turn = new Turn(options, Originals, closing);
        if (!options.Enabled) return (turn, false);
        if (parts.Count == 0) turn.Ask("", ""); // Only pictures, for example.

        var isChanged = false;
        using var limit = options.Limit(closing);
        translating = limit;
        try
        {
            foreach (var part in parts)
            {
                var original = part.Text("text")!;
                if (original.StartsWith(Reminder, StringComparison.Ordinal)) continue;
                var translated = await Suggestions.Translate(chat, part, turn.Translator, limit.Token);
                turn.Ask(original, translated);
                if (translated == original) continue;
                part["text"] = translated;
                isChanged = true;
            }
        }
        finally { translating = null; }
        if (isChanged && plain != null) prompt.ReplaceWith(plain.Text("text"));
        return (turn, isChanged);
    }

    internal override async Task ReadAgent(TextReader output)
    {
        while (await output.ReadLineAsync(closing) is { } line)
            if (Json.TryParse(line) is not { } message || !await Handle(message)) await ToClient.Write(line);
        foreach (var turn in Turns.Values) await turn.FinishAll();
    }

    internal override void Stop()
    {
        foreach (var turn in Turns.Values) turn.Stop();
    }

    internal override void Follow(Options current)
    {
        if (!current.Enabled)
            try { translating?.Cancel(); }
            catch (ObjectDisposedException) { /* This prompt has just been sent. */ }
        Suggestions.Follow(current);
        foreach (var turn in Turns.Values) turn.Follow(current);
    }

    /// <summary>Holds back a piece of an answer. It is sent on later, translated, in the last message that carried a piece.</summary>
    protected Task Stream(Turn turn, int stream, JsonObject message, JsonObject content) =>
        turn.Add(stream, content.Text("text")!, text =>
        {
            content["text"] = text;
            return ToClient.Write(message);
        });

    protected static async Task<bool> TranslateField(Turn turn, JsonObject item, string field)
    {
        if (item.Text(field) is not { } original) return false;
        var display = await turn.Translate(original);
        if (display == original) return false;
        item[field] = display;
        return true;
    }
}
