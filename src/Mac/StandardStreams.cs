namespace LinguaBridge;

internal static partial class StandardStreams
{
    /// <summary>On macOS a child only gets the streams that are given to it, see <see cref="DetachedProcess"/>.</summary>
    internal static void KeepPrivate() { }
}
