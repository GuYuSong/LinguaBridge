using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// Shows the user's own words and cached translations when a Codex chat is opened again. Codex itself only stores what was
/// really sent.
/// </summary>
internal sealed class CodexHistory
{
    const string ReplyRole = "answer";

    readonly DisplayCache prompts = new(EncryptedFolder.Questions), replies = new(EncryptedFolder.Translations);

    static string PromptRole(int part) => "prompt:" + part;

    internal void KeepReply(string thread, string item, string text, string display, bool toDisk) =>
        replies.Put(thread, item, ReplyRole, text, display, toDisk);

    internal void KeepPrompt(string thread, string item, int part, string sent, JsonObject original, bool toDisk) =>
        prompts.Put(thread, item, PromptRole(part), sent, Json.Write(original), toDisk);

    /// <summary>
    /// Replaces the texts below this node by what the user saw. Only the known containers of the protocol are
    /// searched, never tool output or other data. Returns whether anything has changed.
    /// </summary>
    /// <param name="fromDisk">Whether saved translations may be read. What the user wrote is always shown.</param>
    internal bool Show(JsonNode? node, string thread, bool fromDisk)
    {
        var isChanged = false;
        if (node is JsonArray list)
        {
            foreach (var entry in list) isChanged |= Show(entry, thread, fromDisk);
            return isChanged;
        }
        if (node is not JsonObject item) return false;
        if (item.Text("type") != null) return ShowItem(item, thread, fromDisk);
        if (item["thread"] is JsonObject opened)
        {
            thread = opened.Text("id") ?? thread;
            isChanged = Show(opened["turns"], thread, fromDisk);
        }
        foreach (var name in (string[])["turn", "items", "item", "initialTurnsPage", "data", "turns"])
            isChanged |= Show(item[name], thread, fromDisk);
        return isChanged;
    }

    internal bool ShowItem(JsonObject item, string thread, bool fromDisk)
    {
        if (item.Text("id") is not { } id) return false;
        if (item.Text("type") == "agentMessage" && item.Text("text") is { } text)
        {
            if (replies.Get(thread, id, ReplyRole, text, fromDisk) is not { } display) return false;
            item["text"] = display;
            return true;
        }
        if (item.Text("type") != "userMessage" || item["content"] is not JsonArray parts) return false;
        var isChanged = false;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].Text("type") != "text" || parts[i].Text("text") is not { } sent
                || prompts.Get(thread, id, PromptRole(i), sent) is not { } original) continue;
            Restore(parts[i]!.AsObject(), Json.Parse(original));
            isChanged = true;
        }
        return isChanged;
    }

    /// <summary>Gives a prompt part back the text the user wrote, with the file references that belong to it.</summary>
    internal static void Restore(JsonObject part, JsonObject original)
    {
        part["text"] = original.Text("text");
        foreach (var name in (string[])["text_elements", "textElements"])
            if (original[name] is { } references) part[name] = references.DeepClone();
    }
}
