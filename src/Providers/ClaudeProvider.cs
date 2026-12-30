namespace LinguaBridge;

/// <summary>
/// Claude Code, also inside Cage. Its process is one conversation, so every request gets a process of its own. The next
/// one is started ahead, because a request otherwise spends most of its time on that.
/// </summary>
internal sealed class ClaudeProvider : IProviderClient
{
    /// <summary>Including the one that waits. Inside Cage, they share the memory of its virtual machine with the user's chats.</summary>
    const int MaxProcesses = 2;

    readonly ProviderRoute route;
    readonly string model;
    readonly SemaphoreSlim slots = new(MaxProcesses);
    readonly Lock turn = new();
    ProviderProcess? next;
    int running;
    bool isClosed;

    internal ClaudeProvider(ProviderRoute route, string model) => (this.route, this.model) = (route, model);

    public bool IsOpen => !isClosed;

    public Task Open(CancellationToken cancel)
    {
        lock (turn) StartNext();
        return Task.CompletedTask;
    }

    /// <summary>When this fails, the next request starts its process by itself and reports the error.</summary>
    void StartNext()
    {
        if (isClosed || next != null || running >= MaxProcesses) return;
        try { next = Start(); }
        catch { /* See above. */ }
    }

    ProviderProcess Start()
    {
        string[] arguments =
        [
            "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--model", model, "--effort", "low",
            "--tools", "", "--setting-sources", "", "--settings", "{\"disableAllHooks\":true}", "--strict-mcp-config", "--no-session-persistence",
            "--permission-mode", "dontAsk", "--disable-slash-commands", "--system-prompt", ProviderServer.Instructions
        ];
        var command = ProviderProcess.Command(route.Program, ProviderRoute.IsCage(route.Program) ? ["claude", .. arguments] : arguments, route.WorkFolder);
        if (route.AccountFolder != null) command.Environment["CLAUDE_CONFIG_DIR"] = route.AccountFolder;
        command.Environment["CLAUDE_CODE_DISABLE_AUTO_MEMORY"] = "1";
        command.Environment["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";
        return new(command);
    }

    /// <summary>Takes the process that waits, and starts another one in its place.</summary>
    ProviderProcess Take()
    {
        lock (turn)
        {
            if (isClosed) throw new ClientEnded();
            if (next is { HasExited: true })
            {
                next.Dispose();
                next = null;
            }
            var process = next ?? Start();
            next = null;
            running++;
            StartNext();
            return process;
        }
    }

    void Return(ProviderProcess process)
    {
        process.Dispose();
        lock (turn)
        {
            running--;
            StartNext();
        }
        slots.Release();
    }

    public async Task<string> Ask(string prompt, CancellationToken cancel)
    {
        await slots.WaitAsync(cancel);
        ProviderProcess process;
        try { process = Take(); }
        catch
        {
            slots.Release();
            throw;
        }
        try
        {
            using var stop = cancel.Register(process.Kill);
            await process.Input.WriteLineAsync(Json.Write(new { type = "user", message = new { role = "user", content = prompt } }));
            await process.Input.FlushAsync(cancel);
            while (await process.Output.ReadLineAsync(cancel) is { Length: <= ProviderProcess.MaxOutput } line)
            {
                if (Json.TryParse(line) is not { } message || message.Text("type") != "result") continue;
                var text = message.Text("result");
                return message.Flag("is_error") != true && !string.IsNullOrWhiteSpace(text) ? text : throw ProviderServer.Refusal(text);
            }
            throw new ClientEnded();
        }
        catch (IOException) { throw new ClientEnded(); }
        finally { _ = Task.Run(() => Return(process), CancellationToken.None); } // The answer does not wait until it has ended.
    }

    public void Dispose()
    {
        lock (turn)
        {
            isClosed = true;
            next?.Dispose();
            next = null;
        }
    }
}
