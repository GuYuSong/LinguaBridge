using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// The Codex app-server protocol. One connection serves many threads, whose turns overlap. Messages of a thread stay
/// in order, while requests that need an answer, such as permissions, never wait for a translation.
/// </summary>
internal sealed class CodexAdapter(TextWriter agent, TextWriter client, Originals originals, CancellationToken closing)
    : ChatAdapter(agent, client, originals)
{
    const string AnswerDelta = "item/agentMessage/delta", Question = "item/tool/requestUserInput", Sample = "thread/sample";
    const int MaxOpenTurns = 128;
    static readonly TimeSpan TurnLifetime = TimeSpan.FromHours(6);

    /// <summary>Orca waits 45 seconds for a suggestion. That includes the time in which Codex thinks of one.</summary>
    static readonly TimeSpan SuggestionPatience = TimeSpan.FromSeconds(40);

    readonly CodexHistory history = new();
    readonly ThreadQueues prompts = new(), answers = new();
    readonly ConcurrentDictionary<string, Request> requests = new();
    readonly ConcurrentDictionary<string, Turn> latest = new();
    readonly ConcurrentDictionary<(string Thread, string Turn), Turn> turns = new();
    readonly ConcurrentDictionary<(string Thread, string Request), CancellationTokenSource> translating = new();

    /// <summary>The questions of the AI that have no answer yet, by the ID of their request.</summary>
    readonly ConcurrentDictionary<string, (string Thread, Inquiry Inquiry)> inquiries = new();

    /// <summary>The threads that the user has opened or written to. The others belong to subagents.</summary>
    readonly ConcurrentDictionary<string, bool> chats = new();
    readonly Suggestions suggestions = new(closing);
    volatile bool skipsDeltas, isT3;

    internal override bool IsBusy => answers.IsBusy;

    /// <summary>A request whose response matters here: it opens a turn, or returns a suggestion or the history of a thread.</summary>
    /// <param name="Patience">Ends when the client does not wait for the response any longer.</param>
    sealed record Request(string Method, string Thread, Turn? Turn = null, CancellationTokenSource? Patience = null);

    sealed class Turn(Options options, CancellationToken closing) : ChatTurn(options, closing)
    {
        /// <summary>The original prompt parts by the text that was sent. Codex repeats that text to the client.</summary>
        internal ConcurrentDictionary<string, JsonObject> Prompts { get; } = new();
        internal Dictionary<string, ReplyStream> Replies { get; } = [];

        /// <summary>Items that are shown as they are.</summary>
        internal HashSet<string> Untouched { get; } = [];
        internal DateTime Started { get; } = DateTime.UtcNow;
        internal string? Id { get; set; }
    }

    // ---- client to Codex

    internal override async Task ReadClient(TextReader input)
    {
        while (await input.ReadLineAsync(closing) is { } line)
        {
            var message = isT3 ? null : Json.TryParse(line);
            if (message?["result"] is JsonObject result && result["answers"] is JsonObject given
                && message["id"]?.ToJsonString() is { } answered && inquiries.TryRemove(answered, out var open))
            {
                await prompts.Add(open.Thread, async () =>
                {
                    result["answers"] = await open.Inquiry.Restore(given);
                    await ToAgent.Write(message);
                });
                continue;
            }
            if (message?["params"] is not JsonObject parameters || message.Text("method") is not { } method)
            {
                await ToAgent.Write(line);
                continue;
            }
            var id = message["id"]?.ToJsonString();
            var thread = parameters.Text("threadId") ?? "";
            switch (method)
            {
                case "initialize":
                    // T3 translates in its own frontend. If it runs this command by mistake, nothing may be translated twice.
                    isT3 = IsT3(parameters["clientInfo"]);
                    skipsDeltas = parameters["capabilities"]?["optOutNotificationMethods"] is JsonArray skipped && skipped.Any(name => name?.ToString() == AnswerDelta);
                    break;
                case "turn/interrupt":
                    Interrupt(thread, parameters.Text("turnId"));
                    break;
                case "turn/start" or "turn/steer" when thread != "" && id != null:
                    chats[thread] = true;
                    suggestions.Drop(thread);
                    var cancel = translating[(thread, id)] = CancellationTokenSource.CreateLinkedTokenSource(closing);
                    await prompts.Add(thread, async () =>
                    {
                        try { await SendPrompt(line, message, parameters, method, id, thread, cancel); }
                        finally
                        {
                            translating.TryRemove((thread, id), out _);
                            cancel.Dispose();
                        }
                    });
                    continue;
                case "thread/read" or "thread/resume" or "thread/turns/list" or "thread/items/list" or "thread/items/read" or "thread/rollback" when id != null:
                    if (method == "thread/resume") chats[thread] = true;
                    requests[id] = new(method, thread);
                    break;
                case Sample when id != null && parameters.Text("threadSource") == "composer_predictions":
                    requests[id] = new(method, thread, Patience: new(SuggestionPatience));
                    break;
            }
            await ToAgent.Write(line);
        }
        await prompts.Finish();
    }

    static bool IsT3(JsonNode? info)
    {
        return IsT3Name(info.Text("name")) || IsT3Name(info.Text("title"));
        static bool IsT3Name(string? name) => LocalPath.Same(name, "T3 Code") || LocalPath.Same(name, "T3Code");
    }

    async Task SendPrompt(string line, JsonObject message, JsonObject parameters, string method, string id, string thread, CancellationTokenSource cancel)
    {
        Turn turn;
        bool isChanged;
        try
        {
            var running = method == "turn/steer" ? RunningTurn(thread, parameters.Text("expectedTurnId")) : null;
            (turn, isChanged) = await TranslatePrompt(parameters, running is { IsTranslated: true } ? running : null, cancel);
        }
        catch (Exception error)
        {
            if (!IsTurnedOff())
            {
                var reason = NotSent + BridgeError.Describe(error) + "。请检查翻译设置或关闭翻译后重试。";
                await ToClient.Write(Json.Write(new { id = message["id"], error = new { code = -32000, message = reason } }));
                return;
            }
            (turn, isChanged) = (new(CurrentOptions(), closing), false);
        }
        ForgetOldTurns();
        requests[id] = new(method, thread, turn);
        latest[thread] = turn;
        // Never repeated on a broken pipe, because Codex may have received it already.
        await (isChanged ? ToAgent.Write(message) : ToAgent.Write(line));
    }

    /// <param name="parameters">The request. Its text parts are translated in place.</param>
    /// <param name="running">The turn that this question is added to.</param>
    /// <param name="cancel">Gets the time limit of the settings.</param>
    async Task<(Turn Turn, bool IsChanged)> TranslatePrompt(JsonObject parameters, Turn? running, CancellationTokenSource cancel)
    {
        var options = SettingsStore.Load();
        // Structured output, tool results and subagents are for programs, not for the user.
        if (parameters["outputSchema"] != null || parameters["toolOutput"] != null || parameters["parentTurnId"] != null)
            options = options with { Mode = "off" };
        if (running != null && options.Enabled) options = running.Options;
        var turn = running ?? new(options, closing);
        if (!options.Enabled) return (turn, false);

        cancel.CancelAfter(options.TimeLimit);
        var input = parameters["input"] as JsonArray;
        var question = TextOf(input);
        var changed = await TranslateParts(input, parameters.Text("threadId")!, options, cancel.Token);
        cancel.Token.ThrowIfCancellationRequested();
        foreach (var (sent, original) in changed) turn.Prompts[sent] = original;
        turn.Ask(question, TextOf(input));
        return (turn, changed.Count > 0);
    }

    static string TextOf(JsonArray? input) => string.Join("\n\n",
        input?.OfType<JsonObject>().Where(part => part.Text("type") == "text").Select(part => part.Text("text")) ?? []);

    Turn? RunningTurn(string thread, string? turn) =>
        turn != null && turns.TryGetValue((thread, turn), out var expected) ? expected : latest.GetValueOrDefault(thread);

    /// <summary>Translates the text parts in place. Returns the original of every part that has changed, by its new text.</summary>
    async Task<List<(string Sent, JsonObject Original)>> TranslateParts(JsonArray? input, string thread, Options options, CancellationToken cancel)
    {
        var translator = new Translator(options);
        var originals = new List<(string, JsonObject)>();
        foreach (var part in input?.OfType<JsonObject>() ?? [])
        {
            if (part.Text("type") != "text" || part.Text("text") is not { } text) continue;
            var original = part.DeepClone().AsObject();
            var translated = await suggestions.Translate(thread, part, translator, cancel);
            if (translated == text) continue;
            if (string.IsNullOrWhiteSpace(translated)) throw new BridgeError("译文为空");
            part["text"] = translated;
            originals.Add((translated, original));
        }
        return originals;
    }

    void ForgetOldTurns()
    {
        var limit = DateTime.UtcNow - TurnLifetime;
        if (latest.Count > MaxOpenTurns)
            foreach (var entry in latest.Where(entry => entry.Value.Started < limit)) latest.TryRemove(entry);
        if (turns.Count > MaxOpenTurns)
            foreach (var entry in turns.Where(entry => entry.Value.Started < limit)) turns.TryRemove(entry);
    }

    void Interrupt(string thread, string? turn)
    {
        foreach (var (key, cancel) in translating)
            if (key.Thread == thread) Cancel(cancel);
        if (turn != null && turns.TryGetValue((thread, turn), out var known)) known.Stop();
        else if (latest.TryGetValue(thread, out var current) && (turn == null || current.Id == null || current.Id == turn)) current.Stop();
    }

    internal override void Stop()
    {
        foreach (var cancel in translating.Values) Cancel(cancel);
        foreach (var turn in latest.Values.Concat(turns.Values)) turn.Stop();
    }

    internal override void Follow(Options current)
    {
        if (!current.Enabled)
            foreach (var cancel in translating.Values) Cancel(cancel);
        suggestions.Follow(current);
        foreach (var turn in latest.Values.Concat(turns.Values)) turn.Follow(current);
    }

    static void Cancel(CancellationTokenSource source)
    {
        try { source.Cancel(); }
        catch (ObjectDisposedException) { /* This prompt has just been sent. */ }
    }

    // ---- Codex to client

    internal override async Task ReadAgent(TextReader output)
    {
        while (await output.ReadLineAsync(closing) is { } line)
        {
            if (Json.TryParse(line) is not { } message)
            {
                await ToClient.Write(line);
                continue;
            }
            var method = message.Text("method");
            var id = message["id"]?.ToJsonString();
            if (method == null && id != null && requests.TryRemove(id, out var request))
            {
                if (request.Turn != null) await OpenTurn(line, message, request, request.Turn);
                else if (request.Method == Sample) _ = Suggest(line, message, request);
                else await answers.Add(request.Thread, () => SendHistory(line, message, request.Thread));
                continue;
            }
            if (method == Question && id != null && message["params"] is JsonObject asked && asked["questions"] is JsonArray questions
                && asked.Text("threadId") is { } chat && TurnOf(chat, method, asked) is { IsTranslated: true } asking)
            {
                await answers.Add(chat, () => Deliver(line, async () =>
                {
                    var inquiry = await Inquiry.Show(questions, asking);
                    Originals.Add(chat, asking, inquiry.Text, inquiry.Warning);
                    inquiries[id] = (chat, inquiry);
                    await ToClient.Write(message);
                }));
                continue;
            }
            if (method == null || id != null || message["params"] is not JsonObject parameters || parameters.Text("threadId") is not { } thread
                || TurnOf(thread, method, parameters) is not { } turn)
            {
                await ToClient.Write(line);
                continue;
            }
            if (method == "turn/completed" && parameters["turn"].Text("status") is "interrupted" or "failed") turn.Stop();
            await answers.Add(thread, () => Deliver(line, () => SendNotification(line, message, parameters, method, thread, turn)));
        }
        await answers.Finish();
    }

    /// <summary>Whatever goes wrong with a translation, the client gets the message.</summary>
    async Task Deliver(string line, Func<Task> send)
    {
        try { await send(); }
        catch (Exception error) when (error is not IOException)
        {
            StandardStreams.Note("保留原始事件。" + BridgeError.Describe(error));
            await ToClient.Write(line);
        }
    }

    /// <summary>
    /// After a turn, Orca asks Codex what the user may want to write next. The user may write something else meanwhile, so
    /// nothing waits for the translation. If it comes too late, Orca hears that there is no suggestion.
    /// </summary>
    async Task Suggest(string line, JsonObject message, Request request)
    {
        using var patience = request.Patience!;
        if (message["result"] is not JsonObject result || result.Text("text") is not { } text || CurrentOptions() is not { Enabled: true } options)
        {
            await ToClient.Write(line);
            return;
        }
        result["text"] = await suggestions.Show(request.Thread, text, options, patience.Token);
        await ToClient.Write(message);
    }

    /// <summary>The response to turn/start or turn/steer tells which turn the prompt belongs to.</summary>
    async Task OpenTurn(string line, JsonObject message, Request request, Turn turn)
    {
        if (message["error"] != null && turn.Id == null) latest.TryRemove(new(request.Thread, turn)); // No turn has taken it.
        if (message["result"] is JsonObject result)
        {
            if ((result["turn"].Text("id") ?? result.Text("turnId")) is { } id) turn = Bind(request.Thread, id, turn);
            if (turn.Options.Enabled && history.Show(result, request.Thread, turn.Options.Cache))
            {
                await ToClient.Write(message);
                return;
            }
        }
        await ToClient.Write(line);
    }

    /// <summary>
    /// Codex can add a prompt to a turn that is already running. That turn keeps its state and only learns the new prompt,
    /// unless translation has been turned on in the meantime. Then the new prompt takes over.
    /// </summary>
    Turn Bind(string thread, string id, Turn turn)
    {
        turn.Id = id;
        var known = turns.GetOrAdd((thread, id), turn);
        if (known == turn) return turn;
        var (kept, other) = turn.IsTranslated && !known.IsTranslated ? (turn, known) : (known, turn);
        foreach (var (sent, original) in other.Prompts) kept.Prompts[sent] = original;
        if (kept == turn) turns[(thread, id)] = turn;
        else
        {
            if (turn.Question is { } question) known.Ask(question, turn.Sent);
            latest.TryUpdate(thread, known, turn);
        }
        return kept;
    }

    Turn? TurnOf(string thread, string method, JsonObject parameters)
    {
        var id = parameters.Text("turnId") ?? parameters["turn"].Text("id");
        if (id != null && turns.TryGetValue((thread, id), out var known)) return known;
        var isStart = id != null && method == "turn/started";
        if (latest.TryGetValue(thread, out var turn) && (id == null || turn.Id == null || turn.Id == id)) return isStart ? Bind(thread, id!, turn) : turn;
        if (!isStart || !chats.ContainsKey(thread)) return null;
        // Nobody has asked, so Codex goes on by itself.
        turn = new(CurrentOptions(), closing);
        latest.TryAdd(thread, turn);
        return Bind(thread, id!, turn);
    }

    async Task SendHistory(string line, JsonObject message, string thread)
    {
        var isChanged = false;
        try
        {
            var options = SettingsStore.Load();
            isChanged = options.Enabled && history.Show(message["result"], thread, options.Cache);
        }
        catch { /* A chat can always be opened without its translations. */ }
        await (isChanged ? ToClient.Write(message) : ToClient.Write(line));
    }

    async Task SendNotification(string line, JsonObject message, JsonObject parameters, string method, string thread, Turn turn)
    {
        var isChanged = false;
        if (turn.Options.Enabled)
            switch (method)
            {
                case AnswerDelta when parameters.Text("itemId") is { } id && parameters.Text("delta") is { } delta && !turn.Untouched.Contains(id):
                    if (!turn.Replies.TryGetValue(id, out var reply)) turn.Replies[id] = reply = new(turn.Translator);
                    await reply.Add(delta, text => SendDelta(message, parameters, text), turn.Stopped);
                    return;
                case "item/started" or "item/completed" when parameters["item"] is JsonObject item:
                    isChanged = await Show(item, thread, turn, isComplete: method == "item/completed");
                    break;
                case "turn/completed":
                    foreach (var item in (parameters["turn"]?["items"] as JsonArray)?.OfType<JsonObject>() ?? [])
                        isChanged |= await Show(item, thread, turn, isComplete: true);
                    // An interrupted answer may end without a completed item.
                    foreach (var unfinished in turn.Replies.Values)
                    {
                        await unfinished.Finish(turn.Stopped);
                        Originals.Add(thread, turn, unfinished.Source, unfinished.Warning);
                    }
                    turn.Replies.Clear();
                    break;
            }
        if (method == "turn/completed")
        {
            latest.TryRemove(new(thread, turn));
            if (turn.Id != null) turns.TryRemove(new((thread, turn.Id), turn));
        }
        await (isChanged ? ToClient.Write(message) : ToClient.Write(line));
    }

    Task SendDelta(JsonObject message, JsonObject parameters, string text)
    {
        if (skipsDeltas) return Task.CompletedTask;
        parameters["delta"] = text;
        return ToClient.Write(message);
    }

    /// <summary>Puts into an item what the user is to see. Returns whether it has changed.</summary>
    async Task<bool> Show(JsonObject item, string thread, Turn turn, bool isComplete)
    {
        if (item.Text("id") is not { } id) return false;
        if (item.Text("type") == "userMessage" && item["content"] is JsonArray parts) return ShowPrompt(parts, thread, id, turn);
        if (item.Text("type") != "agentMessage" || item.Text("text") is not { } text || turn.Untouched.Contains(id)) return false;

        var isHidden = !turn.Options.TranslateProgress && item.Text("phase") == "commentary" || item["moderation"] != null;
        if (isHidden || !isComplete)
        {
            if (isHidden || text.Length > 0) turn.Untouched.Add(id);
            if (isComplete) turn.Replies.Remove(id); // It became hidden while it was arriving, and is shown as it is now.
            return false;
        }
        if (!turn.Replies.Remove(id, out var reply))
        {
            if (history.ShowItem(item, thread, turn.Options.Cache)) return true;
            reply = new(turn.Translator);
        }
        var display = await reply.Finish(text, turn.Stopped);
        Originals.Add(thread, turn, text, reply.Warning);
        if (display == text)
        {
            turn.Untouched.Add(id);
            return false;
        }
        item["text"] = display;
        history.KeepReply(thread, id, text, display, turn.Options.Cache);
        return true;
    }

    bool ShowPrompt(JsonArray parts, string thread, string item, Turn turn)
    {
        var isChanged = false;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i] is not JsonObject part || part.Text("type") != "text" || part.Text("text") is not { } sent
                || !turn.Prompts.TryGetValue(sent, out var original)) continue;
            CodexHistory.Restore(part, original);
            history.KeepPrompt(thread, item, i, sent, original, turn.Options.Cache);
            isChanged = true;
        }
        return isChanged;
    }
}
