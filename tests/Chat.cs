using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>A chat in Orca, with a test in place of both Orca and the tool behind LinguaBridge.</summary>
internal sealed class Chat : IAsyncDisposable
{
    readonly CancellationTokenSource closing = new();
    readonly Originals originals = new();
    readonly ChatAdapter adapter;
    readonly Task fromTool;

    /// <summary>What Orca and the tool write.</summary>
    internal LineSource Orca { get; } = new();
    internal LineSource Tool { get; } = new();

    /// <summary>What they receive.</summary>
    internal LineSink ToOrca { get; } = new();
    internal LineSink ToTool { get; } = new();

    Chat(Func<Chat, ChatAdapter> connect)
    {
        adapter = connect(this);
        _ = Task.Run(() => adapter.ReadClient(Orca));
        fromTool = Task.Run(() => adapter.ReadAgent(Tool));
    }

    internal static Chat WithClaude() => new(chat => new ClaudeAdapter(chat.ToTool, chat.ToOrca, chat.originals, chat.closing.Token));
    internal static Chat WithCodex() => new(chat => new CodexAdapter(chat.ToTool, chat.ToOrca, chat.originals, chat.closing.Token));

    /// <summary>The protocol of Antigravity and Grok Build.</summary>
    internal static Chat WithAcp() => new(chat => new AcpAdapter(chat.ToTool, chat.ToOrca, chat.originals, chat.closing.Token));

    /// <summary>The settings have been changed while the chat is open.</summary>
    internal void FollowSettings() => adapter.Follow(SettingsStore.Load());

    internal void SayToOrca(params object[] messages) => Array.ForEach(messages, Tool.Send);

    /// <summary>Ends the chat. Returns what the page 原文 shows of it: every question with the answers to it.</summary>
    internal async Task<string> End(string name)
    {
        Tool.End();
        await fromTool.WaitAsync(TimeSpan.FromSeconds(20));
        originals.Dispose();
        return string.Join("; ", Originals.Find([name])!.Turns.Select(turn =>
            $"{turn.Asked?.Question?.ReplaceLineEndings("+") ?? "(nothing)"}: {string.Join(" / ", turn.Answers.Select(answer => answer.Received.Trim()))}"));
    }

    public ValueTask DisposeAsync()
    {
        closing.Cancel();
        adapter.Stop();
        originals.Dispose();
        return ValueTask.CompletedTask;
    }
}
