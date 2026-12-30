namespace LinguaBridge;

/// <summary>Pi answers a single request and ends, so there is nothing to keep open.</summary>
internal sealed class PiProvider(ProviderRoute route, string model) : IProviderClient
{
    public bool IsOpen => true;

    public Task Open(CancellationToken cancel) => Task.CompletedTask;

    public Task<string> Ask(string prompt, CancellationToken cancel)
    {
        var command = ProviderProcess.Command(route.Program,
        [
            "--print", "--model", model, "--no-tools", "--no-extensions", "--no-skills", "--no-session", "--system-prompt", ProviderServer.Instructions
        ]);
        if (route.AccountFolder != null) command.Environment["PI_CODING_AGENT_DIR"] = route.AccountFolder;
        return ProviderProcess.Run(command, prompt, "Pi 未返回译文", cancel);
    }

    public void Dispose() { }
}
