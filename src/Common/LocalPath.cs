using System.Diagnostics.CodeAnalysis;

namespace LinguaBridge;

/// <summary>Rules for paths to programs, models and folders on this computer.</summary>
internal static class LocalPath
{
    const int MaxLength = 500;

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

    /// <summary>
    /// The length of the longest beginning of this path that exists, but not less than <paramref name="least"/>. Null if there is
    /// none, or if looking could take long because the path is no usual one or does not lie on a drive of this computer.
    /// </summary>
    internal static int? ExistingPart(string path, int least)
    {
        if (path.Length > MaxLength || !IsLocal(path) || new DriveInfo(path[..1]).DriveType != DriveType.Fixed) return null;
        for (var length = path.Length; length >= least; length--)
            if (path[length - 1] is not ('/' or '\\' or '.') && Path.Exists(path[..length])) return length;
        return null;
    }

    /// <summary>The folders in PATH, then the given ones. The working directory never takes part.</summary>
    internal static IEnumerable<string> SearchFolders(params string[] others) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(entry => entry.Trim().Trim('"')).Concat(others).Where(IsLocal);
}
