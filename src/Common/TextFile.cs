using System.Text;

namespace LinguaBridge;

internal static class TextFile
{
    internal static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    const int MaxAttempts = 5;

    /// <summary>Another program can have a file open for a moment, for example to check it for viruses.</summary>
    internal static T Retry<T>(Func<T> action)
    {
        for (var attempt = 1; ; attempt++)
            try { return action(); }
            catch when (attempt < MaxAttempts) { Thread.Sleep(50 << attempt); }
    }

    internal static void Retry(Action action) => Retry(() => { action(); return true; });

    /// <summary>Replaces the file in one step, so that a reader never sees half of it.</summary>
    internal static void Save(string path, string text) => Save(path, Utf8.GetBytes(text + "\n"));

    internal static void Save(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(draft, content);
            Retry(() => File.Move(draft, path, overwrite: true));
        }
        finally { File.Delete(draft); }
    }
}
