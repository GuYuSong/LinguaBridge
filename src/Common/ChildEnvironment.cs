using System.Diagnostics;

namespace LinguaBridge;

/// <summary>Builds child environments from system basics, so that credentials of whoever started us stay behind.</summary>
internal static class ChildEnvironment
{
    /// <param name="info">The process about to be started.</param>
    /// <param name="keep">Further variables to pass on when they are set. Without PATH, only the system folders are searched.</param>
    internal static void Restrict(ProcessStartInfo info, params IEnumerable<string> keep)
    {
        // On macOS, HTTPS_PROXY and https_proxy are different variables, and programs use both.
        var kept = Surroundings.Variables.Concat(keep).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in info.Environment.Keys.ToArray())
            if (!kept.Contains(name)) info.Environment.Remove(name);
        info.Environment.TryAdd("PATH", Surroundings.SystemPath);
    }
}
