using System.Collections.Concurrent;

namespace LinguaBridge;

/// <summary>
/// Remembers what messages looked like on screen. A key covers the chat, the message, its role and its exact text.
/// Reopening an old chat only reads from here and never translates again.
/// </summary>
/// <param name="folder">Where that is saved, which also decides for how long.</param>
internal sealed class DisplayCache(EncryptedFolder folder)
{
    const int MaxInMemory = 384, MaxLength = 512_000;

    readonly ConcurrentDictionary<string, string> memory = new();

    static string KeyOf(string thread, string message, string role, string text) =>
        EncryptedFolder.KeyOf(new[] { thread, message, role, text });

    internal void Put(string thread, string message, string role, string text, string display, bool toDisk)
    {
        if (text == display || text.Length + display.Length > MaxLength || thread == "") return;
        var key = KeyOf(thread, message, role, text);
        if (memory.Count >= MaxInMemory) memory.Clear();
        memory[key] = display;
        if (!toDisk || message == "") return;
        try { folder.Save(key, display); }
        catch { /* The copy in memory is enough for this session. */ }
    }

    internal string? Get(string thread, string message, string role, string text, bool fromDisk = true)
    {
        var key = KeyOf(thread, message, role, text);
        if (memory.TryGetValue(key, out var display)) return display;
        return fromDisk && message != "" ? folder.Load(key) : null;
    }

    /// <summary>Forgets what is in memory.</summary>
    internal void Clear() => memory.Clear();
}
