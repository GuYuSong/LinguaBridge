namespace LinguaBridge;

/// <summary>A question in one of Orca's chats, and the answers to it.</summary>
/// <param name="options">The settings when the question was asked. Its answers keep that language and model.</param>
/// <param name="closing">Ends together with the chat.</param>
internal abstract class ChatTurn(Options options, CancellationToken closing)
{
    readonly CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(closing);

    internal Options Options { get; private set; } = options;
    internal Translator Translator { get; } = new(options);

    /// <summary>Marks everything that is kept of this turn, see <see cref="Originals"/>.</summary>
    internal string Key { get; } = Guid.NewGuid().ToString("N")[..12];

    /// <summary>What the user wrote, or null if the AI goes on by itself.</summary>
    internal string? Question { get; private set; }

    /// <summary>What the AI has received instead.</summary>
    internal string Sent { get; private set; } = "";

    bool isNew;

    /// <summary>Notes a question. Another one can follow while the AI is still working on the first.</summary>
    internal void Ask(string question, string sent)
    {
        Question = Join(Question ?? "", question);
        Sent = Join(Sent, sent);
        isNew = true;
    }

    /// <summary>The question and what was sent, to be kept with an answer. Nulls if an earlier answer has them already.</summary>
    internal (string? Question, string? Sent) TakeQuestion() => Interlocked.Exchange(ref isNew, false) ? (Question, Sent) : (null, null);

    /// <summary>Takes over a question that gets no answer of its own.</summary>
    internal void Join(ChatTurn other, bool isEarlier = false)
    {
        if (other.Question is not { } question) return;
        (Question, Sent) = isEarlier ? (Join(question, Question ?? ""), Join(other.Sent, Sent)) : (Join(Question ?? "", question), Join(Sent, other.Sent));
        isNew = true;
    }

    static string Join(string before, string next) => before + (before == "" || next == "" ? "" : "\n\n") + next;

    /// <summary>From here on, answers stay as they arrive.</summary>
    internal CancellationToken Stopped => stopping.Token;

    /// <summary>False when the question was asked with translation turned off, or when it was turned off since.</summary>
    internal bool IsTranslated => Options.Enabled && !stopping.IsCancellationRequested;

    /// <summary>Why that is so, unless the user has interrupted the AI.</summary>
    internal string? StopReason { get; private set; }

    internal void Stop() => stopping.Cancel();

    /// <summary>
    /// Translates what the user says while the AI waits for it. If that fails it is sent as it is, because the client could not
    /// ask the user again.
    /// </summary>
    internal async Task<string> Say(string text)
    {
        if (!IsTranslated) return text;
        var sent = text;
        try
        {
            using var limit = Options.Limit(Stopped);
            sent = await Translator.TranslatePrompt(text, limit.Token);
        }
        catch (Exception error) { StandardStreams.Note(BridgeError.Describe(error) + "，回答按原文发送"); }
        Ask(text, sent);
        return sent;
    }

    /// <summary>The settings have been changed in a panel or in the console menu.</summary>
    internal void Follow(Options current)
    {
        if (current.Allows(Options))
        {
            Options = Options.Following(current);
            return;
        }
        StopReason ??= current.Enabled ? Options.ModelChanged : "翻译已关闭，保留本轮原文。";
        Stop();
    }
}
