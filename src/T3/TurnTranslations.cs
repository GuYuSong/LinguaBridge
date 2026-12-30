using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// The messages of T3's chats. Answers get translated if their prompt was sent through here, or if the AI has gone on
/// without one. Browsing an old chat shows what is cached, and never sends an old message to a translation service.
/// </summary>
internal sealed class TurnTranslations
{
    const string PromptRole = "frontend:prompt", ReplyRole = "frontend:reply", InquiryRole = "frontend:inquiry", SuggestionRole = "frontend:suggestion";
    const int MaxTurns = 256, MaxStreams = 64, MaxPromptsPerReply = 32;
    static readonly TimeSpan TurnLifetime = TimeSpan.FromHours(24), StreamLifetime = TimeSpan.FromMinutes(30);

    /// <param name="Options">The settings when the turn began. Its answers keep that language and model.</param>
    /// <param name="Sent">What the AI received, if there was a prompt and originals are to be shown.</param>
    /// <param name="Started">Turns are forgotten after a day.</param>
    sealed record Turn(Options Options, string Sent, DateTime Started);

    /// <summary>The part of an unfinished answer that is translated already.</summary>
    sealed record Progress(string Source, string Display, DateTime Updated);

    readonly ConcurrentDictionary<(string Thread, string Id), Turn> turns = new();
    readonly ConcurrentDictionary<(string Thread, string Id), Progress> streams = new();
    readonly DisplayCache questions = new(EncryptedFolder.Questions), replies = new(EncryptedFolder.Translations);
    CancellationTokenSource enabled = new();

    internal bool IsActive => !turns.IsEmpty || !streams.IsEmpty;

    /// <summary>Stops all running translations and forgets the open turns, because translation was turned off.</summary>
    internal void Forget()
    {
        Interlocked.Exchange(ref enabled, new()).Cancel();
        turns.Clear();
        streams.Clear();
    }

    internal void ClearCache() => replies.Clear();

    internal async Task<object> Handle(string operation, JsonObject request, Options options, CancellationToken cancel)
    {
        var key = (Thread: PanelRequests.Text(request, "thread"), Id: PanelRequests.Text(request, "id"));
        var text = PanelRequests.Text(request, "text", 1_000_000);
        if (!options.Enabled) return new { text, display = text, enabled = false, show = false };
        using var active = CancellationTokenSource.CreateLinkedTokenSource(cancel, enabled.Token);
        return operation switch
        {
            "send" => await Send(key, text, request.Text("suggestion"), options, active.Token),
            "user" => new { display = Written(key, text, options) },
            "inquiry" => await Inquiry(key, text, request, options, active.Token),
            "suggestion" => new { display = await Suggestion(key, text, options, active.Token) },
            _ => await Reply(key, text, request, options, active.Token)
        };
    }

    /// <param name="suggestion">What the AI itself has written, if the text is the translation of its suggestion.</param>
    async Task<object> Send((string Thread, string Id) key, string text, string? suggestion, Options options, CancellationToken cancel)
    {
        var sent = text;
        // It gets its own words back, unless its language was changed since.
        if (suggestion != null && options.Languages.Ai.AppearsIn(suggestion)) sent = suggestion;
        else if (options.Languages.ToAi.AppliesTo(text) && !text.TrimStart().StartsWith('/')) // Commands of the AI tool stay as they are.
        {
            using var limit = options.Limit(cancel);
            sent = await new Translator(options).TranslatePrompt(text, limit.Token);
            if (string.IsNullOrWhiteSpace(sent)) throw new BridgeError("翻译结果为空");
        }
        cancel.ThrowIfCancellationRequested();
        questions.Put(key.Thread, key.Id, PromptRole, sent, Json.Write(new { display = text, model = ModelProfile.Current(options).Id }), options.Cache);
        Begin(key, sent, options);
        return new
        {
            text = sent, display = text, show = options.ShowOriginals, enabled = true, progress = options.TranslateProgress
        };
    }

    /// <summary>What the user wrote for a prompt that was sent. Null if that was never saved.</summary>
    string? Written((string Thread, string Id) key, string text, Options options)
    {
        if (questions.Get(key.Thread, key.Id, PromptRole, text) is { } saved) return Json.Parse(saved).Text("display");
        return options.Languages.Mine.AppearsIn(text) ? text : null; // In the user's language, it was sent as it is.
    }

    async Task<object> Reply((string Thread, string Id) key, string text, JsonObject request, Options options, CancellationToken cancel)
    {
        var isFinal = request.Flag("final") != false;
        if (isFinal && replies.Get(key.Thread, key.Id, ReplyRole, text, options.Cache) is { } saved) return Json.Parse(saved);
        var prompts = PromptsOf(key, request, options);
        if (prompts.Count == 0) return new { display = text, show = options.ShowOriginals };

        var turn = prompts[^1];
        var isProgress = request.Flag("progress") == true;
        var settings = turn.Options.Following(options);
        if (!options.Allows(settings))
            return new { display = text, show = options.ShowOriginals, sent = turn.Sent, warning = Options.ModelChanged };

        var (display, warning) = isProgress && !settings.TranslateProgress
            ? (text, null)
            : await Translate(key, text, isFinal, settings, cancel);
        cancel.ThrowIfCancellationRequested();
        var answer = new
        {
            display, show = turn.Options.ShowOriginals,
            sent = turn.Options.ShowOriginals && !isProgress ? string.Join("\n\n", prompts.Select(prompt => prompt.Sent).Where(sent => sent.Length > 0)) : "",
            warning
        };
        if (isFinal && warning == null) replies.Put(key.Thread, key.Id, ReplyRole, text, Json.Write(answer), settings.Cache);
        return answer;
    }

    /// <summary>
    /// Questions that the AI asks the user. The text is a JSON list with the texts of every question, as
    /// <see cref="Translator.TranslateInquiry"/> takes them. What is to be shown has the same form, or is null.
    /// </summary>
    async Task<object> Inquiry((string Thread, string Id) key, string text, JsonObject request, Options options, CancellationToken cancel)
    {
        if (replies.Get(key.Thread, key.Id, InquiryRole, text, options.Cache) is { } saved) return new { display = saved };
        // An open question needs an answer now. One that is only read again may be older than the choice of another service.
        if (request.Flag("open") != true && (request.Flag("recent") != true || options.Backend != "local")) return new { display = (string?)null };

        var questions = JsonSerializer.Deserialize<string[][]>(text) ?? [];
        if (questions.Any(texts => texts is not { Length: >= 2 } || texts.Contains(null))) throw new BridgeError("消息字段无效");
        var translator = new Translator(options);
        using var limit = options.Limit(cancel);
        var translated = await Task.WhenAll(questions.Select(texts => translator.TranslateInquiry(texts, limit.Token)));
        cancel.ThrowIfCancellationRequested();
        var display = Json.Write(translated.Select(question => question.Texts));
        var warning = translated.Select(question => question.Warning).FirstOrDefault(reason => reason != null);
        if (warning == null) replies.Put(key.Thread, key.Id, InquiryRole, text, display, options.Cache);
        return new { display, warning };
    }

    /// <summary>
    /// The next prompt that T3 suggests. The user can send it now, so the current settings count. T3 only keeps it in
    /// memory, and so does this.
    /// </summary>
    async Task<string> Suggestion((string Thread, string Id) key, string text, Options options, CancellationToken cancel)
    {
        if (replies.Get(key.Thread, key.Id, SuggestionRole, text, fromDisk: false) is { } known) return known;
        using var limit = options.Limit(cancel);
        var display = await new Translator(options).TranslateSuggestion(text, limit.Token);
        cancel.ThrowIfCancellationRequested();
        replies.Put(key.Thread, key.Id, SuggestionRole, text, display, toDisk: false);
        return display;
    }

    /// <summary>
    /// The turns an answer belongs to, one for each prompt. Without any, it stays as it is: it is old, or its prompt was
    /// sent with translation turned off.
    /// </summary>
    List<Turn> PromptsOf((string Thread, string Id) key, JsonObject request, Options options)
    {
        var ids = (request["prompts"] as JsonArray ?? []).TakeLast(MaxPromptsPerReply)
            .Select(id => id is JsonValue value && value.TryGetValue<string>(out var prompt) ? prompt : "").ToList();
        var known = ids.Select(id => turns.GetValueOrDefault((key.Thread, id))).OfType<Turn>()
            .Where(turn => turn.Started > DateTime.UtcNow - TurnLifetime).ToList();
        if (known.Count > 0 || request.Flag("recent") != true) return known;
        if (ids.Count == 0)
        {
            // The AI also goes on by itself, for example when a command in the background has ended.
            var run = (key.Thread, request.Text("run") ?? key.Id);
            return [turns.GetValueOrDefault(run) ?? Begin(run, "", options)];
        }
        // This service has been started again since the prompt was sent, for example by an update.
        var last = (key.Thread, ids[^1]);
        return request.Text("question") is { } sent && WasTranslated(last, sent, options) ? [Begin(last, sent, options)] : [];
    }

    Turn Begin((string Thread, string Id) key, string sent, Options options)
    {
        var turn = turns[key] = new(options, options.ShowOriginals ? sent : "", DateTime.UtcNow);
        RemoveOld();
        return turn;
    }

    /// <summary>Whether a prompt was sent through here, and nothing that belongs to it would go to another service now.</summary>
    bool WasTranslated((string Thread, string Id) key, string sent, Options options) =>
        questions.Get(key.Thread, key.Id, PromptRole, sent) is { } saved
        && (options.Backend == "local" || Json.Parse(saved).Text("model") == ModelProfile.Current(options).Id);

    /// <summary>T3 sends the whole answer each time. What was translated before is reused as long as it is still its beginning.</summary>
    async Task<(string Display, string? Warning)> Translate((string Thread, string Id) key, string text, bool isFinal, Options options, CancellationToken cancel)
    {
        using var limit = options.Limit(cancel);
        try
        {
            if (!streams.TryGetValue(key, out var done) || !text.StartsWith(done.Source, StringComparison.Ordinal)) done = new("", "", default);
            var rest = text[done.Source.Length..];
            if (!isFinal) rest = rest[..ReplyStream.Piece(rest, options)];
            var display = done.Display + await new Translator(options).TranslateReply(rest, limit.Token);
            if (isFinal) streams.TryRemove(key, out _);
            else if (rest.Length > 0)
            {
                if (streams.Count > MaxStreams) RemoveOld();
                streams[key] = new(done.Source + rest, display, DateTime.UtcNow);
            }
            return (display, null);
        }
        catch (Exception error)
        {
            streams.TryRemove(key, out _);
            return (text, BridgeError.Describe(error));
        }
    }

    void RemoveOld()
    {
        RemoveOld(turns, turn => turn.Started, TurnLifetime, MaxTurns);
        RemoveOld(streams, stream => stream.Updated, StreamLifetime, MaxStreams);
    }

    static void RemoveOld<TValue>(ConcurrentDictionary<(string, string), TValue> entries, Func<TValue, DateTime> time, TimeSpan lifetime, int limit)
    {
        var newestFirst = entries.OrderByDescending(entry => time(entry.Value)).ToList();
        foreach (var (key, _) in newestFirst.Where((entry, position) => position >= limit || time(entry.Value) < DateTime.UtcNow - lifetime))
            entries.TryRemove(key, out _);
    }
}
