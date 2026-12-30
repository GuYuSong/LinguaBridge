using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// Questions that the AI asks the user in one of Orca's chats. Orca shows them translated, and answers with the words it
/// has shown. The AI only knows its own ones, so they are put back.
/// </summary>
internal sealed class Inquiry
{
    /// <summary>Until the questions are translated, nothing shows that the AI is waiting for an answer.</summary>
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>Orca cuts off an answer after 1024 bytes, which are at least this many characters.</summary>
    const int MinCutLength = 300;

    readonly ChatTurn turn;
    readonly List<JsonObject> asked, shown;

    Inquiry(ChatTurn turn, List<JsonObject> asked, List<JsonObject> shown) => (this.turn, this.asked, this.shown) = (turn, asked, shown);

    /// <summary>The questions as the AI has asked them.</summary>
    internal JsonArray Questions => new(asked.Select(question => question.DeepClone()).ToArray());

    /// <summary>The same as plain text, with the options numbered.</summary>
    internal string Text => string.Join("\n\n", asked.Select(question => string.Join("\n\n", new[] { question.Text("header"), question.Text("question") }
        .Concat(OptionsOf(question).Select((option, position) => $"{position + 1}. {option.Text("label")}\n{option.Text("description")}".TrimEnd()))
        .Where(text => !string.IsNullOrEmpty(text)))));

    /// <summary>Why some texts stay as they are.</summary>
    internal string? Warning { get; private set; }

    /// <summary>Translates the questions in place.</summary>
    internal static async Task<Inquiry> Show(JsonArray questions, ChatTurn turn)
    {
        var shown = questions.OfType<JsonObject>().ToList();
        var inquiry = new Inquiry(turn, shown.Select(question => question.DeepClone().AsObject()).ToList(), shown);
        using var limit = turn.Options.Limit(turn.Stopped);
        if (turn.Options.TimeLimit > Patience) limit.CancelAfter(Patience);
        var translated = await Task.WhenAll(shown.Select(question => turn.Translator.TranslateInquiry(TextsOf(question), limit.Token)));
        foreach (var (question, (texts, warning)) in shown.Zip(translated))
        {
            inquiry.Warning ??= warning;
            Replace(question, "header", texts[0]);
            Replace(question, "question", texts[1]);
            foreach (var (option, position) in OptionsOf(question).Select((option, position) => (option, position * 2 + 2)))
            {
                Replace(option, "label", texts[position]);
                Replace(option, "description", texts[position + 1]);
            }
        }
        return inquiry;
    }

    static IEnumerable<JsonObject> OptionsOf(JsonObject question) => (question["options"] as JsonArray)?.OfType<JsonObject>() ?? [];

    /// <summary>As <see cref="Translator.TranslateInquiry"/> takes them.</summary>
    static List<string> TextsOf(JsonObject question) => [question.Text("header") ?? "", question.Text("question") ?? "",
        .. OptionsOf(question).SelectMany(option => new[] { option.Text("label") ?? "", option.Text("description") ?? "" })];

    static void Replace(JsonObject item, string name, string text)
    {
        if (item.Text(name) != null) item[name] = text;
    }

    /// <summary>The answers for the AI. Claude names each one by the text of its question, and Codex by an ID.</summary>
    internal async Task<JsonObject> Restore(JsonObject answers)
    {
        var restored = new JsonObject();
        foreach (var (name, answer) in answers)
        {
            var position = shown.FindIndex(question => (question.Text("id") ?? question.Text("question")) == name);
            if (position < 0) restored[name] = answer?.DeepClone();
            else restored[asked[position].Text("id") ?? asked[position].Text("question") ?? name] = await Restore(position, answer);
        }
        return restored;
    }

    /// <summary>One answer, a list of them, or an object with such a list.</summary>
    async Task<JsonNode?> Restore(int question, JsonNode? answer)
    {
        switch (answer)
        {
            case JsonArray list:
                var restored = new JsonArray();
                foreach (var item in list) restored.Add(await Restore(question, item));
                return restored;
            case JsonObject item when item["answers"] is JsonArray list:
                return new JsonObject { ["answers"] = await Restore(question, list) };
            case JsonValue value when value.TryGetValue<string>(out var text):
                return OwnWords(question, text) ?? (asked[question].Flag("isSecret") == true ? text : await Translate(text));
            default:
                return answer?.DeepClone();
        }
    }

    /// <summary>What the AI calls the option that Orca means, or null if the user has typed the answer.</summary>
    string? OwnWords(int question, string answer)
    {
        foreach (var (own, option) in OptionsOf(asked[question]).Zip(OptionsOf(shown[question])))
        {
            if (answer == option.Text("label")) return own.Text("label");
            // For Codex, Orca adds the description, and cuts off what is too long.
            var full = Describe(option);
            if (answer == full || answer.Length > MinCutLength && answer.EndsWith('…') && full.StartsWith(answer[..^1], StringComparison.Ordinal)) return Describe(own);
        }
        return null;

        static string Describe(JsonObject option) => $"{option.Text("label")} — {option.Text("description")?.Trim()}";
    }

    /// <summary>An answer that cannot be translated is sent as it is. The AI waits for it, and Orca could not ask again.</summary>
    async Task<string> Translate(string text)
    {
        if (!turn.IsTranslated) return text;
        var sent = text;
        try
        {
            using var limit = turn.Options.Limit(turn.Stopped);
            sent = await turn.Translator.TranslatePrompt(text, limit.Token);
        }
        catch (Exception error) { StandardStreams.Note(BridgeError.Describe(error) + "，回答按原文发送"); }
        turn.Ask(text, sent);
        return sent;
    }
}
