using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// The next prompt that the AI suggests in each of Orca's chats. Orca shows it in the empty composer, and Tab puts it there.
/// If the user sends it like that, the AI gets its own words back, because a short text easily changes its meaning when it
/// is translated twice.
/// </summary>
/// <param name="closing">Ends together with the chats.</param>
internal sealed class Suggestions(CancellationToken closing)
{
    sealed class Suggestion(string own, Options options, CancellationTokenSource stopping)
    {
        /// <summary>The words of the AI.</summary>
        internal string Own => own;
        internal Options Options => options;

        /// <summary>What Orca shows instead, as soon as that is known.</summary>
        internal string? Shown { get; set; }

        internal void Stop()
        {
            try { stopping.Cancel(); }
            catch (ObjectDisposedException) { /* It has just been translated. */ }
        }
    }

    /// <summary>The last one of every chat.</summary>
    readonly ConcurrentDictionary<string, Suggestion> latest = new();

    /// <summary>
    /// The suggestion in the user's language, or as it is if it cannot be translated. Null if the chat has gone on in the
    /// meantime.
    /// </summary>
    /// <param name="patience">Ends when Orca does not wait for it any longer.</param>
    internal async Task<string?> Show(string chat, string text, Options options, CancellationToken patience = default)
    {
        Drop(chat);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(closing, patience);
        var suggestion = latest[chat] = new(text.Trim(), options, stopping);
        var shown = suggestion.Own;
        try
        {
            using var limit = options.Limit(stopping.Token);
            shown = (await new Translator(options).TranslateSuggestion(shown, limit.Token)).Trim();
        }
        catch (Exception error)
        {
            if (IsLatest()) StandardStreams.Note(BridgeError.Describe(error) + "，建议的消息按原文显示");
        }
        if (!IsLatest()) return null;
        suggestion.Shown = shown;
        return shown;

        bool IsLatest() => latest.GetValueOrDefault(chat) == suggestion;
    }

    /// <summary>The chat goes on. A suggestion that is still being translated comes too late now.</summary>
    internal void Drop(string chat)
    {
        if (latest.TryGetValue(chat, out var suggestion) && suggestion.Shown == null && latest.TryRemove(new(chat, suggestion))) suggestion.Stop();
    }

    /// <summary>The settings have been changed. No text may go to a service that the user has switched away from.</summary>
    internal void Follow(Options current)
    {
        foreach (var suggestion in latest.Values)
            if (suggestion.Shown == null && !current.Allows(suggestion.Options)) suggestion.Stop();
    }

    /// <summary>
    /// Translates a part of a prompt. A suggestion that comes back as it was shown turns into the words of the AI again,
    /// unless the AI's language was changed since.
    /// </summary>
    internal async Task<string> Translate(string chat, JsonObject part, Translator translator, CancellationToken cancel)
    {
        var text = part.Text("text")!;
        if (latest.GetValueOrDefault(chat) is { Shown: { } shown, Own: var own } && shown != own && translator.Options.Languages.Ai.AppearsIn(own)
            && NotesBefore(shown, text) is { } notes && PromptReferences.In(part, text) == null)
            return await translator.TranslatePrompt(notes, cancel) + own;
        return await translator.TranslatePart(part, cancel);
    }

    /// <summary>
    /// Orca can put notes of its own before the user's words, with an empty line in between. Returns them, or null if the
    /// user has written something else.
    /// </summary>
    static string? NotesBefore(string shown, string text)
    {
        text = text.TrimEnd();
        if (!text.EndsWith(shown, StringComparison.Ordinal)) return null;
        var notes = text[..^shown.Length];
        return string.IsNullOrWhiteSpace(notes) || notes.EndsWith("\n\n", StringComparison.Ordinal) ? notes : null;
    }
}
