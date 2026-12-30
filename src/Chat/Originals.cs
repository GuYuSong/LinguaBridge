using System.Text.Json;

namespace LinguaBridge;

/// <summary>
/// What the user wrote in Orca's chats, and what was really sent and received, for the page 原文 of its panel. Orca itself
/// only sees one side of it, and every chat runs in a process of its own, so there is one encrypted file for each chat.
/// It is kept for good. Answers are only ever added to it, so nothing that is there already can get lost.
/// </summary>
internal sealed class Originals : IDisposable
{
    /// <param name="Chat">The name Orca, the tool and we have for the same chat.</param>
    /// <param name="Turn">The same for everything the AI says to one question.</param>
    /// <param name="Question">That question as the user wrote it, if no earlier answer carries it.</param>
    /// <param name="Sent">What the AI has received instead.</param>
    /// <param name="Received">The answer as it arrived.</param>
    /// <param name="Warning">Why the answer, or the rest of it, was not translated.</param>
    internal sealed record Answer(string Chat, string Turn, long Time, string? Question, string? Sent, string Received, string? Warning);

    /// <param name="Answers">Everything the AI has said to one question, or by itself.</param>
    internal sealed record Turn(string Id, List<Answer> Answers)
    {
        /// <summary>The answer that carries the question. After another question was added to the turn, a later one carries both.</summary>
        internal Answer? Asked => Answers.FindLast(answer => answer.Question != null);
    }

    internal sealed record Chat(string Id, List<Turn> Turns);

    /// <summary>With saving turned off, a file only lasts as long as this process.</summary>
    readonly Dictionary<string, FileStream> unsaved = [];

    /// <summary>Answers to be saved. One that fails, because the disk is full for example, waits here for the next one.</summary>
    readonly Queue<Answer> waiting = [];

    /// <summary>Everything that still has to be written, one after the other.</summary>
    Task writing = Task.CompletedTask;

    internal Originals()
    {
        foreach (var key in EncryptedFolder.UnsavedAnswers.Keys())
            try { File.Delete(EncryptedFolder.UnsavedAnswers.PathOf(key)); } // Left behind by a power failure.
            catch { /* Another chat is using it. */ }
    }

    static string KeyOf(string chat) => EncryptedFolder.KeyOf(new { chat });

    /// <summary>Remembers an answer as the latest one of its chat. The chat goes on without waiting for the disk.</summary>
    internal void Add(string chat, ChatTurn turn, string received, string? warning)
    {
        if (chat == "" || !turn.Options.ShowOriginals || string.IsNullOrWhiteSpace(received)) return;
        var isSaved = turn.Options.Cache;
        // Saving can be turned on during a turn. The first answer that is saved then still needs the question.
        var (question, sent) = isSaved ? turn.TakeQuestion() : (turn.Question, turn.Sent);
        var answer = new Answer(chat, turn.Key, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), question, sent, received, turn.StopReason ?? warning);
        lock (unsaved) writing = writing.ContinueWith(_ => Write(answer, isSaved), TaskScheduler.Default);
    }

    void Write(Answer answer, bool isSaved)
    {
        try
        {
            if (isSaved)
            {
                waiting.Enqueue(answer);
                Save();
                return;
            }
            var key = KeyOf(answer.Chat);
            if (!unsaved.TryGetValue(key, out var file)) unsaved[key] = file = EncryptedFolder.UnsavedAnswers.Open(key, FileOptions.DeleteOnClose);
            EncryptedFolder.Add(file, key, Json.Write(answer));
        }
        catch { /* A chat never depends on this. */ }
    }

    void Save()
    {
        for (; waiting.TryPeek(out var answer); waiting.Dequeue()) EncryptedFolder.Answers.Add(KeyOf(answer.Chat), Json.Write(answer));
    }

    /// <summary>The first of these chats that has answers. Without names, it is the chat that was used last.</summary>
    internal static Chat? Find(IEnumerable<string>? chats) =>
        (chats?.Select(KeyOf) ?? EncryptedFolder.UnsavedAnswers.Keys().Concat(EncryptedFolder.Answers.Keys())).Select(Load).FirstOrDefault(chat => chat != null);

    static Chat? Load(string key)
    {
        var answers = EncryptedFolder.Answers.LoadAll(key).Concat(EncryptedFolder.UnsavedAnswers.LoadAll(key))
            .Select(text => JsonSerializer.Deserialize<Answer>(text, Json.Wire)!).OrderBy(answer => answer.Time).ToList();
        return answers.Count == 0 ? null
            : new(answers[0].Chat, answers.GroupBy(answer => answer.Turn).Select(turn => new Turn(turn.Key, turn.ToList())).ToList());
    }

    public void Dispose()
    {
        Task.WaitAny([writing.ContinueWith(_ => Save(), TaskScheduler.Default)], TimeSpan.FromSeconds(5));
        foreach (var file in unsaved.Values) file.Dispose();
    }
}
