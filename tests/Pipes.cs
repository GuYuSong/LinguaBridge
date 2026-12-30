using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace LinguaBridge;

/// <summary>Lines that arrive one after the other, like the output of a program.</summary>
internal sealed class LineSource : TextReader
{
    readonly Channel<string> lines = Channel.CreateUnbounded<string>();

    internal void Send(object message) => lines.Writer.TryWrite(message as string ?? Json.Write(message));

    internal void End() => lines.Writer.TryComplete();

    public override async ValueTask<string?> ReadLineAsync(CancellationToken cancel)
    {
        try { return await lines.Reader.ReadAsync(cancel); }
        catch (ChannelClosedException) { return null; }
    }
}

/// <summary>Collects the messages that are written, one per line.</summary>
internal sealed class LineSink : TextWriter
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    readonly List<string> lines = [];

    public override Encoding Encoding => Encoding.UTF8;

    public override Task WriteLineAsync(string? line)
    {
        lock (lines) lines.Add(line!);
        return Task.CompletedTask;
    }

    internal List<JsonNode> Messages
    {
        get { lock (lines) return lines.ConvertAll(line => JsonNode.Parse(line)!); }
    }

    /// <summary>The first message of this kind, as soon as it has arrived.</summary>
    internal async Task<JsonNode> Wait(Func<JsonNode, bool> isWanted)
    {
        for (var end = DateTime.UtcNow + Patience; DateTime.UtcNow < end; await Task.Delay(10))
            if (Messages.Find(message => isWanted(message)) is { } found) return found;
        throw new AssertFailedException("This message never came. Received:\n" + string.Join("\n", Messages.Select(Json.Write)));
    }
}
