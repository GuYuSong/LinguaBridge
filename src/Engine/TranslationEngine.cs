using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text.Json;

namespace LinguaBridge;

/// <summary>A model that is ready to translate: a file that is loaded, or a provider's client that is open.</summary>
internal interface IModelServer : IDisposable
{
    Task<string> Complete(ModelQuery query, CancellationToken cancel);
}

/// <summary>
/// The engine process keeps one model ready for all chats and T3, and ends after a while without work.
/// Clients of the same account reach it through a named pipe, one query per connection.
/// </summary>
internal static class TranslationEngine
{
    const string ModelVariable = "LINGUABRIDGE_ENGINE_MODEL";
    const int MaxConnections = 12;
    static readonly TimeSpan QueryLimit = TimeSpan.FromSeconds(150);

    sealed record Answer(string? Text, string? Error, bool IsRefusal = false);

    /// <summary>Every model has an engine of its own, and so has a file that was replaced and a provider after an update of this program.</summary>
    static string NameOf(ModelProfile model)
    {
        if (model.Host != null) return Name(new { Install.Home, model.Id, build = typeof(TranslationEngine).Module.ModuleVersionId });
        var file = new FileInfo(model.Path);
        return Name(new { Install.Home, file.FullName, file.Length, file.LastWriteTimeUtc });

        static string Name(object identity) => "LinguaBridge-v2-" + Fingerprint.Of(identity, 32);
    }

    static Task<bool> EnsureRunning(ModelProfile model)
    {
        var gate = NameOf(model);
        return BackgroundService.Ensure(gate, () => Gate.IsTaken(gate), () =>
        {
            var info = new ProcessStartInfo(Install.Program) { Arguments = "bridge engine" };
            ChildEnvironment.Restrict(info, model.Host == null ? [] : [.. ProviderProcess.SessionVariables, "T3CODE_HOME"]);
            info.Environment["LINGUABRIDGE_HOME"] = Install.Home;
            info.Environment[ModelVariable] = model.Host == null ? model.Path : Json.Write(model);
            return info;
        });
    }

    /// <summary>
    /// Starts the engine ahead of a message, or keeps it from ending just before one. A provider's client is opened at
    /// once, while a file is only loaded when it is needed, because it takes far more memory.
    /// </summary>
    internal static async Task<bool> Wake(Options options)
    {
        if (options is not { Enabled: true, Backend: "local" or "host" } || ModelProfile.Current(options) is not { IsReady: true } model
            || !await EnsureRunning(model)) return false;
        try
        {
            // An engine counts its idle time from the last visit.
            await using var visit = Connection(model);
            await visit.ConnectAsync(1000);
        }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException) { /* It is busy, or only just starting. */ }
        return true;
    }

    static NamedPipeClientStream Connection(ModelProfile model) =>
        new(".", Gate.PipeOf(NameOf(model)), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    internal static async Task<string> Complete(ModelProfile model, ModelQuery query, CancellationToken cancel)
    {
        if (model.IsLocal && !File.Exists(Install.LlamaServer)) throw new BridgeError("缺少 llama-server，请运行安装脚本");
        if (model.IsLocal && !File.Exists(model.Path)) throw new BridgeError("找不到该本地翻译模型，请重新选择或运行安装脚本");
        // An engine can end in the very moment in which a client reaches it. The next one then gets the query.
        var answer = await Ask(model, query, cancel) ?? await Ask(model, query, cancel);
        if (!string.IsNullOrEmpty(answer?.Text)) return answer.Text;
        var error = answer?.Error ?? "本机翻译进程中断";
        throw answer is { IsRefusal: true } ? new ProviderRefusal(error) : new BridgeError(error);
    }

    /// <summary>Returns null if the engine has ended without an answer.</summary>
    static async Task<Answer?> Ask(ModelProfile model, ModelQuery query, CancellationToken cancel)
    {
        await using var pipe = Connection(model);
        try
        {
            // An engine with many queries takes the next one later, and one that is just ending is replaced as soon as it has gone.
            for (var patience = 90; !pipe.IsConnected; patience = 1000)
                try { await pipe.ConnectAsync(patience, cancel); }
                catch (TimeoutException)
                {
                    if (!await EnsureRunning(model).WaitAsync(cancel)) throw new BridgeError("本机翻译进程无法启动");
                }

            using var reader = new StreamReader(pipe, TextFile.Utf8, leaveOpen: true);
            await pipe.WriteAsync(TextFile.Utf8.GetBytes(Json.Write(query) + "\n"), cancel);
            return await reader.ReadLineAsync(cancel) is { } line ? JsonSerializer.Deserialize<Answer>(line, Json.Wire) : null;
        }
        catch (Exception error) when (error is IOException or SocketException) { return null; }
    }

    /// <summary>The engine process itself (<c>bridge engine</c>).</summary>
    internal static async Task Serve()
    {
        var model = Environment.GetEnvironmentVariable(ModelVariable) switch
        {
            null => ModelProfile.Default,
            ['{', ..] provider => JsonSerializer.Deserialize<ModelProfile>(provider, Json.Wire)!,
            var path => ModelProfile.Local(path)
        };
        model.Validate();
        var name = NameOf(model);
        using var gate = new Gate(name);
        if (!gate.IsMine) return;
        using IModelServer server = model.Host != null ? new ProviderServer(model.Host) : new LlamaServer(model.Path);
        var idleLimit = TimeSpan.FromSeconds(SettingsStore.Load().IdleSeconds);
        using var watch = SettingsWatch.Start(options => idleLimit = TimeSpan.FromSeconds(options.IdleSeconds));
        var idle = Stopwatch.StartNew();
        var running = new List<Task>();
        var next = Listen();
        while (running.Count > 0 || idle.Elapsed <= idleLimit)
        {
            if (running.Count >= MaxConnections) await Task.WhenAny(running);
            running.RemoveAll(task => task.IsCompleted);
            if (running.Count > 0) idle.Restart();
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try { await next.WaitForConnectionAsync(wait.Token); }
            catch (OperationCanceledException) { continue; }
            idle.Restart();
            // On macOS, a client that arrives while nobody listens is lost, so the next pipe is there before this one is served.
            var pipe = next;
            next = Listen();
            running.Add(Handle(pipe, server));
        }
        await next.DisposeAsync(); // Before the gate opens, because it could otherwise take the file of the next engine's pipe with it on macOS.
        gate.Dispose(); // Ending the model takes a moment. A new query must not wait for this engine any more, but start the next one.

        NamedPipeServerStream Listen() => new(Gate.PipeOf(name), PipeDirection.InOut, 16, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    static async Task Handle(NamedPipeServerStream pipe, IModelServer server)
    {
        await using var connection = pipe;
        try
        {
            using var limit = new CancellationTokenSource(QueryLimit);
            using var reader = new StreamReader(pipe, TextFile.Utf8, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, TextFile.Utf8, leaveOpen: true) { AutoFlush = true };
            var line = await reader.ReadLineAsync(limit.Token);
            if (line is not { Length: <= 100_000 }) return;
            if (JsonSerializer.Deserialize<ModelQuery>(line, Json.Wire) is not
                { Prompt.Length: <= 24_000, MaxTokens: >= 1 and <= ModelQuery.TokenLimit } query) return;

            // A client sends nothing after its query. When this read ends early, it has gone and its translation can stop.
            using var answered = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
            _ = reader.ReadLineAsync(answered.Token).AsTask().ContinueWith(_ =>
            {
                try { limit.Cancel(); }
                catch (ObjectDisposedException) { /* Already answered. */ }
            }, TaskScheduler.Default);

            Answer answer;
            try { answer = new(await server.Complete(query, limit.Token), null); }
            catch (Exception error) { answer = new(null, BridgeError.Describe(error), error is ProviderRefusal); }
            if (!limit.IsCancellationRequested) await writer.WriteLineAsync(Json.Write(answer).AsMemory(), limit.Token);
            answered.Cancel();
        }
        catch { /* The client left while its translation was running. */ }
    }
}
