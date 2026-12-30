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

    /// <summary>The turn that the tool is working on in every open chat.</summary>
    protected ConcurrentDictionary<string, Turn> Turns { get; } = new();

    /// <summary>
    /// Prompts that were sent while the tool was still working on an earlier one, in this order. It takes them up during that
    /// turn or after it, and until then everything it says belongs to the earlier prompt. Also the lock for new turns.
    /// </summary>
    readonly List<(string Chat, Turn Turn)> waiting = [];

    protected Suggestions Suggestions { get; } = new(closing);

    /// <summary>Stops the translation of a prompt. There is only one at a time.</summary>
    volatile CancellationTokenSource? translating;

    volatile bool isHandling;

    internal override bool IsBusy => isHandling;

    protected sealed class Turn(Options options, Originals originals, CancellationToken closing) : ChatTurn(options, closing)
    {
        const int MaxFinished = 128, MaxLength = 500_000;

        readonly Dictionary<int, ReplyStream> streams = [];
        readonly Dictionary<string, string> finished = [];

        /// <summary>The name Orca knows this chat by.</summary>
        internal string Chat { get; set; } = "";

        /// <summary>The ID of its prompt. The tool uses it to tell what it is working on.</summary>
        internal string? Prompt { get; set; }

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
        lock (waiting) return Turns.GetOrAdd(chat, _ => new(CurrentOptions(), Originals, closing));
    }

    /// <summary>A prompt is about to be sent.</summary>
    void Accept(string chat, Turn turn)
    {
        lock (waiting)
        {
            if (!Turns.TryAdd(chat, turn))
            {
                waiting.Add((chat, turn));
                return;
            }
            // Not every tool tells that it takes up a prompt during a turn. One that still waits now was answered long ago.
            for (var i = waiting.Count - 1; i >= 0; i--)
            {
                if (waiting[i].Chat != chat) continue;
                turn.Join(waiting[i].Turn, isEarlier: true);
                waiting.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// The tool has taken up this prompt. If it has not finished with an earlier one, the answers belong to both from now on.
    /// Nothing happens for a prompt that does not wait.
    /// </summary>
    protected async Task TakeUp(string prompt)
    {
        string chat;
        Turn turn;
        lock (waiting)
        {
            var position = waiting.FindIndex(entry => entry.Turn.Prompt == prompt);
            if (position < 0) return;
            (chat, turn) = waiting[position];
            waiting.RemoveAt(position);
            if (Turns.TryAdd(chat, turn)) return;
        }
        var running = Turns[chat];
        // Translation can have been turned on in the meantime. Then the new prompt takes over.
        if (running.IsTranslated || !turn.IsTranslated) running.Join(turn);
        else
        {
            await running.FinishAll();
            Turns[chat] = turn;
        }
    }

    /// <summary>The tool goes on with the earliest prompt that waits. Null without one.</summary>
    protected Turn? Next(string chat)
    {
        lock (waiting)
        {
            var position = waiting.FindIndex(entry => entry.Chat == chat);
            if (position < 0) return null;
            var turn = Turns[chat] = waiting[position].Turn;
            waiting.RemoveAt(position);
            return turn;
        }
    }

    /// <summary>The tool will not take up this prompt any more.</summary>
    protected void Withdraw(string prompt)
    {
        lock (waiting) waiting.RemoveAll(entry => entry.Turn.Prompt == prompt);
    }

    IEnumerable<Turn> AllTurns
    {
        get { lock (waiting) return [.. Turns.Values, .. waiting.Select(entry => entry.Turn)]; }
    }

    /// <summary>The chat a client message belongs to.</summary>
    protected abstract string? ChatOf(JsonObject message);

    protected abstract bool IsInterrupt(JsonObject message);

    /// <summary>The content of a prompt, or null for every other message.</summary>
    protected abstract JsonNode? PromptOf(JsonObject message);

    /// <summary>Notes in a turn by which names the tool knows its prompt and its chat.</summary>
    protected abstract void Identify(Turn turn, JsonObject message, string chat);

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
                (turn, isChanged) = (new(CurrentOptions(), Originals, closing), false);
            }
            Identify(turn, message!, chat!);
            Accept(chat!, turn);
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
        // Messages the client generates by itself are not the user's words. Neither is a mere command of the tool, and Orca sends
        // some of its own to read their output. With words behind it, a command is a question like any other.
        if (parts.FirstOrDefault().Text("text") is { } first && (first.TrimStart().StartsWith('/') && !options.Languages.ToAi.AppliesTo(first)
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
        {
            isHandling = true;
            try
            {
                var isSent = false;
                try { isSent = Json.TryParse(line) is { } message && await Handle(message); }
                catch (Exception error) when (error is not IOException) { StandardStreams.Note("保留原始事件。" + BridgeError.Describe(error)); }
                if (!isSent) await ToClient.Write(line);
            }
            finally { isHandling = false; }
        }
        isHandling = true; // The tool can end in the middle of an answer.
        foreach (var turn in Turns.Values) await turn.FinishAll();
    }

    internal override void Stop()
    {
        foreach (var turn in AllTurns) turn.Stop();
    }

    internal override void Follow(Options current)
    {
        if (!current.Enabled)
            try { translating?.Cancel(); }
            catch (ObjectDisposedException) { /* This prompt has just been sent. */ }
        Suggestions.Follow(current);
        foreach (var turn in AllTurns) turn.Follow(current);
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
