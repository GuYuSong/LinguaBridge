using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Sits between a chat client such as Orca and the native tool, and translates what they say to each other.</summary>
/// <param name="agent">The input of the tool. Both writers have to flush by themselves.</param>
/// <param name="client">Our own output, which the client reads.</param>
/// <param name="originals">Keeps what was really sent and received.</param>
internal abstract class ChatAdapter(TextWriter agent, TextWriter client, Originals originals)
{
    protected const string NotSent = "LinguaBridge · 未发送此消息。";

    protected Originals Originals => originals;

    protected LineWriter ToAgent { get; } = new(agent);
    protected LineWriter ToClient { get; } = new(client);

    /// <summary>Passes on what the client sends until it closes the connection.</summary>
    internal abstract Task ReadClient(TextReader input);

    /// <summary>Passes on what the tool sends until it ends.</summary>
    internal abstract Task ReadAgent(TextReader output);

    /// <summary>Whether something the tool has said is still being translated.</summary>
    internal abstract bool IsBusy { get; }

    /// <summary>Ends all running translations.</summary>
    internal abstract void Stop();

    /// <summary>The settings have been changed while this chat is open.</summary>
    internal abstract void Follow(Options current);

    /// <summary>
    /// Whether translation has been turned off by now. A question whose translation fails or was stopped is then
    /// sent as it was written.
    /// </summary>
    protected static bool IsTurnedOff()
    {
        try { return !SettingsStore.Load().Enabled; }
        catch (BridgeError) { return false; }
    }

    /// <summary>
    /// The settings for a turn without a question. The AI also goes on by itself, for example when a command in the
    /// background has ended.
    /// </summary>
    protected static Options CurrentOptions()
    {
        try { return SettingsStore.Load(); }
        catch (BridgeError) { return new() { Mode = "off" }; } // Half edited. The answer then stays as it is.
    }

    /// <summary>The protocols are one JSON message per line, written by several tasks at the same time.</summary>
    protected sealed class LineWriter(TextWriter writer)
    {
        readonly SemaphoreSlim turn = new(1);

        internal Task Write(JsonNode message) => Write(Json.Write(message));

        internal async Task Write(string line)
        {
            await turn.WaitAsync();
            try { await writer.WriteLineAsync(line); }
            finally { turn.Release(); }
        }
    }
}
