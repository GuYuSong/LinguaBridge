using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace LinguaBridge;

/// <summary>A client has ended before it answered. That says nothing about the request, so another one can try it again.</summary>
internal sealed class ClientEnded : Exception;

/// <summary>
/// The JSON-RPC connection to a client that stays open. Several conversations share it, and each only gets its own
/// messages. A client that asks for a permission, tool or file is refused, and that conversation ends.
/// </summary>
internal sealed class ProviderConnection : IDisposable
{
    /// <summary>Something that has happened in a conversation.</summary>
    internal readonly record struct Notice(string Method, JsonNode? Parameters);

    readonly ProviderProcess? process;
    readonly TextReader output;
    readonly TextWriter input;
    readonly SemaphoreSlim writing = new(1);
    readonly ConcurrentDictionary<string, TaskCompletionSource<JsonObject>> calls = new();
    readonly ConcurrentDictionary<string, Conversation> conversations = new();
    volatile bool isOpen = true;
    int lastId;

    internal ProviderConnection(ProcessStartInfo command, bool freeDescendants = false) : this(new ProviderProcess(command, freeDescendants)) { }

    ProviderConnection(ProviderProcess process) : this(process.Output, process.Input, process.Folder) => this.process = process;

    internal ProviderConnection(TextReader output, TextWriter input, string folder)
    {
        (this.output, this.input, Folder) = (output, input, folder);
        _ = Listen();
    }

    internal bool IsOpen => isOpen;

    /// <summary>Where the client runs.</summary>
    internal string Folder { get; }

    /// <summary>The notices of one thread or session, in the order they arrive.</summary>
    internal sealed class Conversation(ProviderConnection connection, string name) : IDisposable
    {
        readonly Channel<Notice> notices = Channel.CreateUnbounded<Notice>();

        internal void Add(Notice notice) => notices.Writer.TryWrite(notice);

        /// <summary>Nothing more will come. The reader still gets everything that is there already.</summary>
        internal void End(Exception? error = null) => notices.Writer.TryComplete(error);

        internal IAsyncEnumerable<Notice> Read(CancellationToken cancel) => notices.Reader.ReadAllAsync(cancel);

        public void Dispose() => connection.conversations.TryRemove(name, out _);
    }

    async Task Listen()
    {
        try
        {
            while (await output.ReadLineAsync(CancellationToken.None) is { Length: <= ProviderProcess.MaxOutput } line)
                if (!string.IsNullOrWhiteSpace(line)) Receive(Json.Parse(line));
        }
        catch { /* It was closed, or has said something that is not part of the protocol. */ }
        isOpen = false;
        foreach (var call in calls.Values) call.TrySetException(new ClientEnded());
        foreach (var conversation in conversations.Values) conversation.End(new ClientEnded());
    }

    void Receive(JsonObject message)
    {
        var (id, method, parameters) = (message["id"], message.Text("method"), message["params"]);
        if (method == null)
        {
            if (id != null && calls.TryGetValue(id.ToString(), out var call)) call.TrySetResult(message);
            return;
        }
        var name = parameters.Text("threadId") ?? parameters.Text("sessionId");
        var conversation = name == null ? null : conversations.GetValueOrDefault(name);
        if (id == null)
        {
            conversation?.Add(new(method, parameters));
            return;
        }
        _ = Refuse(id, method);
        foreach (var other in conversations.Values)
            if (name == null || other == conversation) other.End(new BridgeError("翻译模型请求了额外权限，已拒绝并停止"));
    }

    Task Refuse(JsonNode id, string method) => Write(method == "session/request_permission"
        ? new { jsonrpc = "2.0", id, result = new { outcome = new { outcome = "cancelled" } } }
        : new { jsonrpc = "2.0", id, error = new { code = -32601, message = "Unavailable in translation mode" } });

    /// <summary>Follows a thread or session from here on.</summary>
    internal Conversation Follow(string name)
    {
        var conversation = conversations[name] = new(this, name);
        return isOpen ? conversation : throw new ClientEnded();
    }

    internal async Task<JsonObject> Call(string method, object parameters, CancellationToken cancel)
    {
        var id = Interlocked.Increment(ref lastId);
        var answer = calls[id.ToString()] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (!isOpen) throw new ClientEnded();
            await Write(new { jsonrpc = "2.0", id, method, @params = parameters }).WaitAsync(cancel);
            var message = await answer.Task.WaitAsync(cancel);
            if (message["error"] is { } error)
                throw ProviderServer.Refusal(error["data"].Text("details") ?? error.Text("message"), error["code"]?.ToString());
            return message["result"] as JsonObject ?? new();
        }
        finally { calls.TryRemove(id.ToString(), out _); }
    }

    /// <summary>Tells the client something that it does not answer.</summary>
    internal Task Notify(string method, object parameters) => Write(new { jsonrpc = "2.0", method, @params = parameters });

    /// <summary>Always writes the whole line, because half of one would spoil it for all conversations.</summary>
    async Task Write(object message)
    {
        await writing.WaitAsync();
        try
        {
            await input.WriteLineAsync(Json.Write(message));
            await input.FlushAsync();
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { throw new ClientEnded(); }
        finally { writing.Release(); }
    }

    public void Dispose() => process?.Dispose();
}
