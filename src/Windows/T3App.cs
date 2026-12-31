using System.Diagnostics;

namespace LinguaBridge;

/// <summary>The desktop version of T3 Code on this computer.</summary>
internal static class T3App
{
    /// <summary>How to get to the menu View.</summary>
    internal const string MenuHint = "请在 T3 按 Alt，";

    /// <summary>T3CODE_DESKTOP_EXE points to one in an unusual place.</summary>
    static string Program
    {
        get
        {
            if (Environment.GetEnvironmentVariable("T3CODE_DESKTOP_EXE") is { Length: > 0 } custom)
                return Path.IsPathFullyQualified(custom) && Programs.IsProgramName(custom)
                    ? custom
                    : throw new BridgeError("T3CODE_DESKTOP_EXE 需要 T3 Code 的完整程序路径");
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "t3code");
            string beta = Path.Combine(folder, "T3 Code (Beta).exe"), stable = Path.Combine(folder, "T3 Code.exe");
            return !File.Exists(beta) && File.Exists(stable) ? stable : beta;
        }
    }

    internal static string Version => File.Exists(Program) ? FileVersionInfo.GetVersionInfo(Program).FileVersion ?? "未知" : "未安装";

    /// <summary>The Electron archive that contains T3's interface.</summary>
    internal static string Archive => Path.Combine(Path.GetDirectoryName(Program)!, "resources", "server.asar");

    internal static void Open()
    {
        using var t3 = Process.Start(new ProcessStartInfo(Program) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Program)! });
    }
}
