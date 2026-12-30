using System.Diagnostics;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// The Cursor client makes the model and effort of each session the user's new default, and keeps the text of all sessions.
/// Those of translations go to this folder instead, which disappears together with the client. The sign-in lies elsewhere.
/// </summary>
internal sealed class CursorFolder : IDisposable
{
    static readonly string[] Tools = ["Shell(*)", "Read(*)", "Write(*)", "WebFetch(*)", "Mcp(*:*)"];

    readonly string path = Directory.CreateTempSubdirectory("LinguaBridge-Cursor-").FullName;

    /// <param name="userFolder">Where the client keeps the settings of the user.</param>
    /// <param name="command">Gets to know the folder.</param>
    internal CursorFolder(string userFolder, ProcessStartInfo command)
    {
        const string file = "cli-config.json";
        var settings = JsonNode.Parse(Json.Write(new
        {
            version = 1, editor = new { vimMode = false }, permissions = new { allow = Array.Empty<string>(), deny = Tools }
        }))!;
        JsonObject? own = null;
        try { own = Json.TryParse(File.ReadAllText(Path.Combine(userFolder, file))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The client has not been used yet. */ }
        // The chosen team, which pays, and how to pass a proxy that does not know HTTP/2.
        foreach (var name in new[] { "authInfo", "network" })
            if (own?[name] is JsonObject value) settings[name] = value.DeepClone();
        TextFile.Save(Path.Combine(path, file), settings.ToJsonString());
        command.Environment["CURSOR_CONFIG_DIR"] = command.Environment["CURSOR_DATA_DIR"] = path;
    }

    public void Dispose()
    {
        // A client that has just been ended can hold its files for another moment.
        try { TextFile.Retry(() => Directory.Delete(path, recursive: true)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
