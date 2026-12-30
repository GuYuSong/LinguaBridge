namespace LinguaBridge;

/// <summary>Finds the user's own codex.exe. Only explicit locations count, never the working directory of a project.</summary>
internal static class CodexClient
{
    const string FileName = "codex.exe";

    /// <param name="configured">The path from the settings. Other places are only searched when it is empty.</param>
    internal static string Find(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return IsNative(configured) ? Path.GetFullPath(configured) : throw new BridgeError("codexPath 应指向原版 codex.exe 的完整路径");
        return LocalPath.SearchFolders().Select(folder => Path.Combine(folder, FileName)).FirstOrDefault(IsNative)
            ?? FromDesktopApp() ?? FromNpm() ?? throw new BridgeError("未找到原版 codex.exe，请在 settings.json 指定 codexPath");
    }

    internal static string? TryFind(string? configured)
    {
        try { return Find(configured); }
        catch (Exception error) when (error is BridgeError or IOException or UnauthorizedAccessException) { return null; }
    }

    static bool IsNative(string path) => Path.IsPathFullyQualified(path) && File.Exists(path)
        && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
        && !LocalPath.Same(Path.GetFullPath(path), Path.GetFullPath(Install.Program)) && !Install.IsBridge(path);

    /// <summary>The Codex app keeps every version in a folder of its own.</summary>
    static string? FromDesktopApp()
    {
        var versions = Path.Combine(LocalPath.LocalAppData, "OpenAI", "Codex", "bin");
        return !Directory.Exists(versions) ? null : Directory.EnumerateDirectories(versions)
            .Select(version => Path.Combine(version, FileName)).Where(IsNative).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    static string? FromNpm()
    {
        var package = Path.Combine(LocalPath.AppData, "npm", "node_modules", "@openai", "codex");
        return !Directory.Exists(package) ? null : Directory.EnumerateFiles(package, FileName, SearchOption.AllDirectories).FirstOrDefault(IsNative);
    }
}
