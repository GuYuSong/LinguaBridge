namespace LinguaBridge;

internal static partial class StandardStreams
{
    // A chat client reads this pipe as UTF-8. Console.Error would use the system code page there.
    static readonly Lazy<TextWriter> Errors = new(() => Console.IsErrorRedirected
        ? TextWriter.Synchronized(new StreamWriter(Console.OpenStandardError(), TextFile.Utf8) { AutoFlush = true })
        : Console.Error);

    internal static void Note(string message) => Errors.Value.WriteLine("[LinguaBridge] " + message);
}
