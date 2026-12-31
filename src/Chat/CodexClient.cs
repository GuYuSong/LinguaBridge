namespace LinguaBridge;

/// <summary>Finds the user's own Codex. Only explicit locations count, never the working directory of a project.</summary>
internal static class CodexClient
{
    internal static readonly string FileName = Programs.FileName("codex");

    /// <param name="configured">The path from the settings. Other places are only searched when it is empty.</param>
    internal static string Find(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return IsNative(configured) ? Path.GetFullPath(configured) : throw new BridgeError($"codexPath 应指向原版 {FileName} 的完整路径");
        return LocalPath.SearchFolders().Select(folder => Path.Combine(folder, FileName)).Concat(Programs.Codex()).FirstOrDefault(IsNative)
            ?? throw new BridgeError($"未找到原版 {FileName}，请在 settings.json 指定 codexPath");
    }

    internal static string? TryFind(string? configured)
    {
        try { return Find(configured); }
        catch (Exception error) when (error is BridgeError or IOException or UnauthorizedAccessException) { return null; }
    }

    static bool IsNative(string path) => Path.IsPathFullyQualified(path) && Programs.Exists(path)
        && !LocalPath.Same(Path.GetFullPath(path), Path.GetFullPath(Install.Program)) && !Install.IsBridge(path);
}
