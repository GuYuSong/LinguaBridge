namespace LinguaBridge;

/// <summary>
/// A folder with copies of chat messages that only this account of the computer can read. Each file is named by a key of 64
/// hexadecimal digits, which also takes part in its encryption. Every line of a file is a text of its own.
/// </summary>
/// <param name="isCache">Whether files disappear after a week, or earlier when there are too many. All others stay for good.</param>
internal sealed class EncryptedFolder(string path, string extension, bool isCache = false)
{
    const int KeyLength = 64, MaxFiles = 5000;
    const long MaxTotalSize = 64_000_000;
    static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>Translated answers, see <see cref="DisplayCache"/>.</summary>
    internal static readonly EncryptedFolder Translations = new(Install.Cache, ".view", isCache: true);

    /// <summary>Questions as the user wrote them, see <see cref="DisplayCache"/>.</summary>
    internal static readonly EncryptedFolder Questions = new(Install.Originals, ".question");

    /// <summary>What was really sent and received in Orca's chats, see <see cref="LinguaBridge.Originals"/>.</summary>
    internal static readonly EncryptedFolder Answers = new(Install.Originals, ".answers");

    /// <summary>The same with saving turned off. These files disappear together with the process that writes them.</summary>
    internal static readonly EncryptedFolder UnsavedAnswers = new(Install.Originals, ".unsaved");

    internal static string KeyOf(object content) => Fingerprint.Of(content, KeyLength);

    internal string PathOf(string key) => Path.Combine(path, key + extension);

    /// <summary>Saves a text as the only one under its key.</summary>
    internal void Save(string key, string text)
    {
        TextFile.Save(PathOf(key), Encrypt(key, text));
        if (isCache && Random.Shared.Next(20) == 0) RemoveFiles(all: false);
    }

    /// <summary>Adds a text to those under its key. They are not written again.</summary>
    internal void Add(string key, string text) => TextFile.Retry(() =>
    {
        // Unlike Windows, macOS lets several processes add to a file at once, and they would overwrite each other's text.
        using var file = Open(key, share: OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None);
        Add(file, key, text);
    });

    /// <summary>Opens a file for adding texts to it. Others can read it meanwhile, but not change or delete it.</summary>
    internal FileStream Open(string key, FileOptions options = FileOptions.None, FileShare share = FileShare.Read)
    {
        Directory.CreateDirectory(path);
        return new(PathOf(key), FileMode.Append, FileAccess.Write, share, 1, options);
    }

    /// <summary>Adds a text to an open file. It begins a new line, so that one that a power failure has cut off spoils no other.</summary>
    internal static void Add(FileStream file, string key, string text)
    {
        file.Write(TextFile.Utf8.GetBytes("\n" + Encrypt(key, text)));
        file.Flush(flushToDisk: true);
    }

    /// <summary>The text under this key, or null when there is none, or when it is damaged or too old.</summary>
    internal string? Load(string key) => LoadAll(key).FirstOrDefault();

    /// <summary>All texts under this key in the order they were added, without damaged ones.</summary>
    internal List<string> LoadAll(string key)
    {
        try { return TextFile.Retry(() => Lines(key)).Select(line => Decrypt(key, line)).OfType<string>().ToList(); }
        catch { return []; }
    }

    string[] Lines(string key)
    {
        var file = new FileInfo(PathOf(key));
        if (!file.Exists || IsExpired(file)) return [];
        // Its writer may change, replace or delete the file at any moment, and must not be kept from it.
        using var reader = new StreamReader(file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), TextFile.Utf8);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    static string Encrypt(string key, string text) =>
        Convert.ToBase64String(AccountEncryption.Protect(TextFile.Utf8.GetBytes(text), Convert.FromHexString(key)));

    static string? Decrypt(string key, string line)
    {
        try { return TextFile.Utf8.GetString(AccountEncryption.Unprotect(Convert.FromBase64String(line), Convert.FromHexString(key))); }
        catch { return null; }
    }

    /// <summary>The keys of all files, the latest first.</summary>
    internal IEnumerable<string> Keys() => Files().Where(file => !IsExpired(file)).Select(file => Path.GetFileNameWithoutExtension(file.Name));

    /// <summary>Removes the files that no process has open. macOS would let us delete the others too, so each is opened first.</summary>
    internal void RemoveUnused()
    {
        foreach (var file in Files())
            try { new FileStream(file.FullName, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose).Dispose(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* In use. */ }
    }

    /// <summary>Removes everything, or what is too old or too much.</summary>
    internal void RemoveFiles(bool all)
    {
        var kept = 0;
        var size = 0L;
        foreach (var file in Files())
        {
            try
            {
                size += file.Length;
                if (all || ++kept > MaxFiles || size > MaxTotalSize || IsExpired(file)) file.Delete();
            }
            catch when (!all) { /* In use. The next round gets it. */ }
        }
    }

    List<FileInfo> Files()
    {
        var folder = new DirectoryInfo(path);
        return !folder.Exists ? [] : folder.EnumerateFiles("*" + extension)
            .Where(file => file.Name.Length == KeyLength + extension.Length && file.Name[..KeyLength].All(Uri.IsHexDigit))
            .OrderByDescending(file => file.LastWriteTimeUtc).ToList();
    }

    bool IsExpired(FileInfo file) => isCache && file.LastWriteTimeUtc < DateTime.UtcNow - Lifetime;
}
