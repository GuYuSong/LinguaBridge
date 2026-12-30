using System.Text;

namespace LinguaBridge;

internal static class TextFile
{
    internal static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Replaces the file in one step, so that a reader never sees half of it.</summary>
    internal static void Save(string path, string text) => Save(path, Utf8.GetBytes(text + "\n"));

    internal static void Save(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(draft, content);
            File.Move(draft, path, overwrite: true);
        }
        finally { File.Delete(draft); }
    }
}
