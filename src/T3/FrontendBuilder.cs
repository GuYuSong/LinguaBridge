using System.Reflection;
using System.Security.Cryptography;

namespace LinguaBridge;

/// <summary>
/// Creates the folder for T3's "Use Custom Frontend" from the interface files of the T3 installed on this computer.
/// The installed program, its settings and its database are only read, never written.
/// </summary>
internal static class FrontendBuilder
{
    const string Marker = "linguabridge-build.json";

    /// <summary>The files from t3-frontend, which are embedded in this program.</summary>
    static readonly string[] OwnFiles = Assembly.GetExecutingAssembly().GetManifestResourceNames().Order(StringComparer.Ordinal).ToArray();

    /// <summary>Changes with every build of this program, because the edits to T3's files are part of its code.</summary>
    static readonly string BuildId = Convert.ToHexString(SHA256.HashData(OwnFiles.SelectMany(OwnFile).ToArray()))[..20]
        + "-" + typeof(FrontendBuilder).Module.ModuleVersionId.ToString("N");

    static string MarkerPath => Path.Combine(Install.Frontend, Marker);

    internal static bool SupportsInstalledT3 => T3App.Version == FrontendPatches.SupportedVersion;

    /// <summary>True when the folder holds the result of exactly this program version.</summary>
    internal static bool IsReady
    {
        get
        {
            try
            {
                return Json.Parse(File.ReadAllText(MarkerPath)).Text("build") == BuildId
                    && OwnFiles.Append("index.html").All(name => File.Exists(Path.Combine(Install.Frontend, name)));
            }
            catch { return false; }
        }
    }

    internal static object Build()
    {
        if (!SupportsInstalledT3)
            throw new BridgeError($"本版自定义前端匹配 T3 Code {FrontendPatches.SupportedVersion}，当前为 {T3App.Version}。请先使用 T3 自带前端。");
        using var t3 = new AsarArchive(T3App.Archive, "apps", "server", "dist", "client");
        var changed = FrontendPatches.Create(t3);
        var page = FrontendPatches.Page(t3, BuildId, OwnFiles.Where(name => name.EndsWith(".js")));

        RequirePlainFolder(Install.Home);
        RequirePlainFolder(Install.Frontend);
        if (!File.Exists(MarkerPath))
        {
            if (Directory.EnumerateFileSystemEntries(Install.Frontend).Any()) throw new BridgeError("t3-frontend 目录已存在其他内容，未覆盖");
            TextFile.Save(MarkerPath, Json.Write(new { build = "pending" }));
        }
        foreach (var name in t3.Names.Where(name => name != "index.html")) Write(name, t3.Read(name));
        foreach (var (name, content) in changed) Write(name, content);
        foreach (var name in OwnFiles) Write(name, OwnFile(name));
        // T3 reloads open windows when this file changes, so everything it refers to has to be there first.
        Write("index.html", page);

        var result = new { build = BuildId, t3 = FrontendPatches.SupportedVersion, folder = Install.Frontend, assets = t3.Names.Count };
        TextFile.Save(MarkerPath, Json.Write(result));
        return result;
    }

    static byte[] OwnFile(string name)
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!;
        var content = new byte[resource.Length];
        resource.ReadExactly(content);
        return content;
    }

    static void Write(string name, byte[] content)
    {
        var folder = Install.Frontend;
        foreach (var segment in name.Split('/')[..^1]) RequirePlainFolder(folder = Path.Combine(folder, segment));
        var path = Path.Combine(Install.Frontend, name);
        if (File.Exists(path))
        {
            if (LocalPath.IsLink(path)) throw new BridgeError("前端文件为链接，已停止更新");
            if (new FileInfo(path).Length == content.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(content)) return;
        }
        TextFile.Save(path, content);
    }

    static void RequirePlainFolder(string path)
    {
        Directory.CreateDirectory(path);
        if (LocalPath.IsLink(path)) throw new BridgeError("无法向链接目录安装 T3 翻译前端");
    }
}
