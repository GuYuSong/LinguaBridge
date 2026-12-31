using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>What macOS itself provides: its variables, folders and drives.</summary>
internal static partial class Surroundings
{
    /// <summary>The variables that every program needs. None of them contains credentials.</summary>
    internal static readonly string[] Variables =
        ["HOME", "USER", "LOGNAME", "SHELL", "TMPDIR", "LANG", "LC_ALL", "LC_CTYPE", "__CF_USER_TEXT_ENCODING", "DOTNET_ROOT", "DOTNET_ROOT_ARM64", "DOTNET_ROOT_X64"];

    /// <summary>PATH with nothing but the folders of macOS.</summary>
    internal const string SystemPath = "/usr/bin:/bin:/usr/sbin:/sbin";

    static readonly TimeSpan ShellLimit = TimeSpan.FromSeconds(8), Known = TimeSpan.FromMinutes(10), Unknown = TimeSpan.FromSeconds(20);

    static readonly Dictionary<string, (string? Value, DateTime Until)> fromProfile = [];

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z_0-9]*\z")]
    private static partial Regex VariableName { get; }

    /// <summary>
    /// A variable that the user has set permanently. On macOS that is done in the profile of the shell, for example in ~/.zshrc.
    /// Programs that no terminal has started do not get it, so the shell is asked, as T3 and Orca do for PATH.
    /// </summary>
    internal static string? Variable(string name)
    {
        if (Environment.GetEnvironmentVariable(name) is { } own && !string.IsNullOrWhiteSpace(own)) return own;
        // Every part of a text asks for the same key at the same moment, and the shell can take a second.
        lock (fromProfile)
        {
            if (fromProfile.TryGetValue(name, out var known) && known.Until > DateTime.UtcNow) return known.Value;
            var value = ReadProfile(name);
            fromProfile[name] = (value, DateTime.UtcNow + (value == null ? Unknown : Known));
            return value;
        }
    }

    static string? ReadProfile(string name)
    {
        // In a terminal, the shell has read the profile already. A second one would compete with it for the terminal.
        if (!VariableName.IsMatch(name) || HasTerminal) return null;
        const string mark = "LinguaBridge-variable";
        var shell = Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } own ? own : "/bin/zsh";
        try
        {
            // A profile can print something too.
            var output = SystemTool.Run(shell, ["-ilc", $"echo; echo {mark}; printenv {name}"], limit: ShellLimit).Output;
            var lines = output.Split('\n').SkipWhile(line => line.Trim() != mark).Skip(1);
            return lines.FirstOrDefault()?.Trim() is { Length: > 0 } value ? value : null;
        }
        catch (Exception error) when (error is TimeoutException or System.ComponentModel.Win32Exception) { return null; }
    }

    static bool HasTerminal
    {
        get
        {
            try
            {
                using var terminal = File.OpenHandle("/dev/tty", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    /// <summary>
    /// Whether a path lies on a drive of this computer, where looking at files is fast. The first folders would ask other
    /// computers, and a server that has gone can take long to be noticed.
    /// </summary>
    internal static bool IsOnFixedDrive(string path)
    {
        if (path.StartsWith("/net/") || path.StartsWith("/home/") || path.StartsWith("/Network/")) return false;
        var volume = path.StartsWith("/Volumes/") ? string.Join('/', path.Split('/').Take(3)) : "/";
        var looking = Task.Run(() => new DriveInfo(volume).DriveType == DriveType.Fixed);
        try { return looking.Wait(300) && looking.Result; }
        catch (AggregateException) { return false; }
    }
}
