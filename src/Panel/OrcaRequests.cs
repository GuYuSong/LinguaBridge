using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// What only Orca's panel asks for. T3 keeps the originals of its chats itself and lets a page use the clipboard.
/// </summary>
internal static class OrcaRequests
{
    const int MaxChats = 50;

    /// <summary>Orca draws lists of up to 500 entries, and lets an answer to the panel have up to one megabyte.</summary>
    const int MaxListed = 200, MaxText = 120_000, MaxTitle = 60;

    internal static async Task<object> Handle(JsonObject request)
    {
        var options = SettingsStore.Load();
        switch (PanelRequests.Text(request, "op"))
        {
            case "originals":
                return Show(request);
            case "translate":
                using (var limit = options.Limit())
                    return new { text = await new Translator(options).TranslateReply(Untranslated(request), limit.Token) };
            case "copy":
                Clipboard.SetText(PanelRequests.Text(request, "text", 1_000_000));
                return new { };
            default:
                return await PanelRequests.Handle(request, options);
        }
    }

    /// <summary>
    /// Shows the requested turn of the first given chat that has answers, or else the latest one. Of a long chat it lists
    /// the turns around the shown one, so that all of them can be reached.
    /// </summary>
    static object Show(JsonObject request)
    {
        var names = (request["chats"] as JsonArray)?.OfType<JsonValue>().Take(MaxChats).Select(name => name.TryGetValue<string>(out var text) ? text : "");
        var chat = Originals.Find(names);
        var turns = chat?.Turns.AsEnumerable().Reverse().ToList() ?? [];
        var position = Math.Max(turns.FindIndex(turn => turn.Id == request.Text("id")), 0);
        var listed = turns.Skip(Math.Clamp(position - MaxListed / 2, 0, Math.Max(turns.Count - MaxListed, 0))).Take(MaxListed);
        return new
        {
            chat = chat?.Id, latest = turns.FirstOrDefault()?.Id,
            turns = listed.Select(turn => new { turn.Id, turn.Answers[0].Time, question = turn.Asked?.Question is { } question ? TitleOf(question) : null }),
            shown = turns.Count == 0 ? null : Describe(turns[position])
        };
    }

    static object Describe(Originals.Turn turn) => new
    {
        turn.Id, question = turn.Asked?.Question is { } question ? Shorten(question) : null, sent = Shorten(turn.Asked?.Sent ?? ""),
        received = Shorten(turn.Answers[^1].Received), earlier = Shorten(Join(turn.Answers.SkipLast(1))),
        turn.Answers.FindLast(answer => answer.Warning != null)?.Warning
    };

    static string Join(IEnumerable<Originals.Answer> answers) => string.Join("\n\n", answers.Select(answer => answer.Received));

    static string Untranslated(JsonObject request)
    {
        var turn = Originals.Find([PanelRequests.Text(request, "chat")])?.Turns.Find(turn => turn.Id == request.Text("id"));
        return turn == null ? throw new BridgeError("没有找到这轮对话的原文") : Join(turn.Answers.Where(answer => answer.Warning != null));
    }

    /// <summary>The first line of a question that has words, without its Markdown signs. Names the turn in the list.</summary>
    static string TitleOf(string question)
    {
        var line = question.Split('\n').Select(line => line.Trim(' ', '\t', '\r', '#', '>', '*', '-', '_', '`')).FirstOrDefault(line => line.Any(char.IsLetterOrDigit))
            ?? question.Trim().ReplaceLineEndings(" ");
        return line.Length <= MaxTitle ? line : Cut(line, MaxTitle) + "…";
    }

    static string Shorten(string text) => text.Length <= MaxText ? text : Cut(text, MaxText) + "\n…";

    static string Cut(string text, int length) => text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
}
