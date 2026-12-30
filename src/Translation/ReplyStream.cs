using System.Buffers;
using System.Text;

namespace LinguaBridge;

/// <summary>
/// Translates an answer while it is still being written. Text is held back until a line, block or sentence is complete,
/// so code blocks and links are never cut in two. After a failure the rest of the answer passes through unchanged.
/// </summary>
internal sealed class ReplyStream(Translator translator)
{
    /// <summary>
    /// A provider's model needs seconds for every request, however short, and each one counts for the user's account.
    /// So it gets at least this much text at once.
    /// </summary>
    const int MinProviderPiece = 300;

    /// <summary>Without one of these in the new text, looking for a boundary is pointless.</summary>
    static readonly SearchValues<char> BoundarySigns = SearchValues.Create("\n!?. 。！？؟।");

    readonly StringBuilder source = new(), display = new(), pending = new();
    readonly bool isProvider = translator.Options.Backend == "host";
    Func<string, Task>? emit;

    /// <summary>The piece a provider's model is working on. The answer goes on arriving meanwhile, and all of that is the next piece.</summary>
    Task working = Task.CompletedTask;

    internal string Source => source.ToString();
    internal string Display => display.ToString();

    /// <summary>Why the rest of the answer is not translated.</summary>
    internal string? Warning { get; private set; }

    /// <param name="delta">The text that has just arrived.</param>
    /// <param name="send">Delivers translated text in the form of the message that carried this delta.</param>
    /// <param name="cancel">Stops the translation, not the delivery.</param>
    internal async Task Add(string delta, Func<string, Task> send, CancellationToken cancel)
    {
        emit = send;
        source.Append(delta);
        pending.Append(delta);
        if (!working.IsCompleted) return;
        await working;
        if (Warning != null) await Flush(pending.Length, cancel);
        else if (!delta.AsSpan().ContainsAny(BoundarySigns)) return;
        else if (isProvider) working = Flush(Piece(pending.ToString(), translator.Options), cancel);
        else await Flush(Boundary(pending.ToString()), cancel);
    }

    /// <summary>Delivers the rest and returns the complete translation.</summary>
    internal async Task<string> Finish(CancellationToken cancel)
    {
        await working;
        await Flush(pending.Length, cancel);
        return Display;
    }

    /// <summary>Ends with the final text of the client. It may differ from what was streamed, and then it is what counts.</summary>
    internal async Task<string> Finish(string final, CancellationToken cancel)
    {
        if (emit != null && (final.Length == 0 || final == Source)) return await Finish(cancel);
        await working;
        var translated = await Translate(final, cancel);
        if (emit != null && display.Length == 0 && translated.Length > 0) await emit(translated);
        return translated;
    }

    async Task Flush(int length, CancellationToken cancel)
    {
        if (length == 0) return;
        var text = pending.ToString(0, length);
        pending.Remove(0, length);
        var translated = await Translate(text, cancel);
        display.Append(translated);
        if (translated.Length > 0) await emit!(translated);
    }

    async Task<string> Translate(string text, CancellationToken cancel)
    {
        if (Warning != null) return text;
        try
        {
            using var limit = translator.Options.Limit(cancel);
            return await translator.TranslateReply(text, limit.Token);
        }
        catch (Exception error)
        {
            Warning = BridgeError.Describe(error);
            StandardStreams.Note(Warning + "，保留原文");
            return text;
        }
    }

    /// <summary>How much of an unfinished answer is to be translated now.</summary>
    internal static int Piece(string text, Options options) =>
        Boundary(text) is var complete && (options.Backend != "host" || complete >= MinProviderPiece) ? complete : 0;

    /// <summary>How much of an unfinished answer can be translated already.</summary>
    static int Boundary(string text)
    {
        // A JSON document is only recognizable, and then left alone, as a whole.
        if (Json.MayBecomeDocument(text)) return 0;
        var complete = 0;
        var fence = new CodeFence();
        for (int start = 0, end; (end = text.IndexOf('\n', start)) >= 0; start = end + 1)
        {
            fence.Accept(text[start..end]);
            if (!fence.IsOpen) complete = end + 1;
        }
        if (complete > 0 || fence.IsOpen || text.Length < 100 || text.AsSpan().ContainsAny('`', '[') || text.Contains("**")) return complete;
        if (text.AsSpan().TrimStart() is ['|', ..]) return 0; // The row of a table is only recognizable as a whole.

        // One long line ends after a sentence. The next one must have begun, or this could be a decimal, an address or a file name.
        for (var i = 45; i + 2 < text.Length; i++)
        {
            if (text[i] is '.' or '?' or '!' && text[i + 1] == ' ' && char.IsUpper(text[i + 2])) complete = i + 2;
            if (text[i] is '。' or '！' or '？' or '؟' or '।' && char.IsLetter(text[i + 1])) complete = i + 1;
        }
        return complete;
    }
}
