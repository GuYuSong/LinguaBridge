using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>The desktop version of T3 Code on this computer.</summary>
internal static partial class T3App
{
    /// <summary>How to get to the menu View.</summary>
    internal const string MenuHint = "请在屏幕顶部的 T3 菜单栏";

    const string BundleEnding = ".app";

    static readonly string[] Names = ["T3 Code (Beta)" + BundleEnding, "T3 Code" + BundleEnding];

    /// <summary>T3CODE_DESKTOP_EXE points to one in an unusual place, or to the program inside it.</summary>
    static string Bundle
    {
        get
        {
            if (Environment.GetEnvironmentVariable("T3CODE_DESKTOP_EXE") is { Length: > 0 } custom)
                return Path.IsPathFullyQualified(custom) && (custom + "/").IndexOf(BundleEnding + "/", StringComparison.OrdinalIgnoreCase) is var end and > 0
                    ? custom[..(end + BundleEnding.Length)]
                    : throw new BridgeError("T3CODE_DESKTOP_EXE 需要 T3 Code 的完整程序路径");
            var places = (from folder in Programs.ApplicationFolders from name in Names select Path.Combine(folder, name)).ToList();
            return places.Find(Directory.Exists) ?? places[0];
        }
    }

    [GeneratedRegex(@"<key>CFBundleShortVersionString</key>\s*<string>\s*([^<]+?)\s*</string>")]
    private static partial Regex VersionEntry { get; }

    internal static string Version
    {
        get
        {
            var description = Path.Combine(Bundle, "Contents", "Info.plist");
            if (!File.Exists(description)) return "未安装";
            return VersionEntry.Match(File.ReadAllText(description)) is { Success: true } entry ? entry.Groups[1].Value : "未知";
        }
    }

    /// <summary>The Electron archive that contains T3's interface.</summary>
    internal static string Archive => Path.Combine(Bundle, "Contents", "Resources", "app.asar");

    internal static void Open()
    {
        if (SystemTool.Run("/usr/bin/open", [Bundle], limit: TimeSpan.FromSeconds(20)).Code != 0) throw new BridgeError("无法打开 T3 Code");
    }
}
