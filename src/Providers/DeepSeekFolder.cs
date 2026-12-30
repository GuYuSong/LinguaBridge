namespace LinguaBridge;

/// <summary>
/// DeepSeek Harness has no switch for sessions without tools, and lists every session among those of the user. A patch for
/// its configuration turns the tools off and keeps the sessions in this folder, which disappears together with the client.
/// </summary>
internal sealed class DeepSeekFolder : IDisposable
{
    static readonly string[] Unwanted =
    [
        "agent-instructions", "session-title-llm", "session-telemetry-otel", "session-projection-cache", "tool-bash", "tool-pwsh",
        "tool-jobs", "tool-fs", "tool-fs-search", "tool-skill", "tool-agent-team", "tool-subagent", "tool-subagent-control",
        "tool-subagent-fork", "tool-workflow", "tool-todo", "tool-goal", "tool-web", "mcp-resources", "tool-working-directory", "tool-plugin-manager"
    ];

    readonly string path = Directory.CreateTempSubdirectory("LinguaBridge-DeepSeek-").FullName;
    string Patch => Path.Combine(path, "translation.yml");
    string Sessions => Path.Combine(path, "sessions");

    internal DeepSeekFolder()
    {
        object[] patch = [.. Unwanted.Select(id => new { id, disabled = true }), new { id = "session-persistence-jsonl", config = new { root = Sessions } }];
        TextFile.Save(Patch, Json.Write(patch)); // JSON is valid YAML.
    }

    /// <summary>Starts the command line tool inside the desktop program. Orca also uses this profile, the only one with the user's sign-in.</summary>
    internal string[] Arguments(string program) =>
    [
        "--expose-internals", Path.Combine(Path.GetDirectoryName(program)!, "resources", "app.asar", "dsh", "node_modules",
            "@deepseek-ai", "dsh-desktop-host", "lib", "cli.js"), "--profile", "acp", "--patch", Patch
    ];

    /// <summary>Deletes what was kept of a session that has ended.</summary>
    internal void Forget(string session)
    {
        foreach (var folder in Directory.GetDirectories(Sessions, session, SearchOption.AllDirectories)) Directory.Delete(folder, recursive: true);
    }

    public void Dispose()
    {
        try { Directory.Delete(path, recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
