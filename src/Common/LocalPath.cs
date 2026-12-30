using System.Diagnostics.CodeAnalysis;

namespace LinguaBridge;

/// <summary>Rules for paths to programs, models and folders on this computer.</summary>
internal static class LocalPath
{
    internal static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    internal static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>A complete path on a local drive, neither relative nor on a network share.</summary>
    internal static bool IsLocal([NotNullWhen(true)] string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path)
        && !path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith("//", StringComparison.Ordinal);

    internal static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    internal static bool IsNamed(string? path, string fileName) => Same(Path.GetFileName(path), fileName);

    internal static bool IsInside(string path, string folder) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + "\\", StringComparison.OrdinalIgnoreCase);

    internal static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    /// <summary>The folders in PATH, then the given ones. The working directory never takes part.</summary>
    internal static IEnumerable<string> SearchFolders(params string[] others) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(entry => entry.Trim().Trim('"')).Concat(others).Where(IsLocal);
}
