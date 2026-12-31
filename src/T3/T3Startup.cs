using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// Starts the translation service together with T3. An existing Codex provider gets our launcher as its command.
/// The launcher wakes the service and hands everything else to the original Codex, which is remembered in t3-start.json.
/// </summary>
internal static class T3Startup
{
    /// <summary>Whether a provider starts our launcher, and whether that will work.</summary>
    internal sealed record State(string File, bool Connected, bool AutoStart, string? InstanceId, bool Changed);

    sealed record OriginalCommand(string File, string Instance, string? Original, bool HadConfig);

    static string Launcher => Install.InBin(Install.T3Command);
    static string RecordPath => Path.Combine(Install.Home, "t3-start.json");

    internal static bool IsLauncher(string? path) =>
        path != null && Path.IsPathFullyQualified(path) && LocalPath.Same(Path.GetFullPath(path), Launcher);

    /// <summary>The Codex behind a provider's command, looking through our own launcher.</summary>
    internal static string NativeCodex(string? command)
    {
        if (IsLauncher(command)) command = ReadRecord().Original;
        return CodexClient.Find(LocalPath.Same(command, "codex") || LocalPath.Same(command, CodexClient.FileName) ? null : command);
    }

    static OriginalCommand ReadRecord()
    {
        if (!File.Exists(RecordPath)) throw new BridgeError("未找到原版 Codex 路径记录");
        return JsonSerializer.Deserialize<OriginalCommand>(File.ReadAllText(RecordPath), Json.Wire) ?? throw new BridgeError("原版 Codex 路径记录不可用");
    }

    internal static State Read() => new Session().State;

    /// <summary>Uses the launcher in the first suitable Codex provider. Nothing changes when there is none.</summary>
    internal static State Connect()
    {
        var session = new Session();
        if (session.Linked != null || !File.Exists(Launcher)) return session.State;
        foreach (var (id, instance) in session.Codex.OrderByDescending(provider => provider.Id == "codex"))
        {
            if (T3Settings.EnabledSetting(instance) == false) continue;
            var config = instance["config"] as JsonObject;
            var command = config.Text("binaryPath");
            if (command == null && config?.ContainsKey("binaryPath") == true) continue;
            try { NativeCodex(command); }
            catch (BridgeError) { continue; }
            if (File.Exists(RecordPath) && !LocalPath.Same(ReadRecord().File, session.FilePath))
                throw new BridgeError("启动器已接入另一份 T3 配置，未覆盖原命令");
            // Saved first, so that even after a crash the launcher always knows where to go.
            TextFile.Save(RecordPath, Json.Write(new OriginalCommand(session.FilePath, id, command, config != null)));
            if (config == null) instance["config"] = config = new JsonObject();
            config["binaryPath"] = Launcher;
            return session.Save(id);
        }
        return session.State;
    }

    /// <summary>Puts the original command back.</summary>
    internal static State Disconnect()
    {
        var session = new Session();
        if (session.Linked is not { } id) return session.State;
        var record = ReadRecord();
        if (!LocalPath.Same(record.File, session.FilePath) || record.Instance != id || record.Original is { } original && Install.IsBridge(original))
            throw new BridgeError("原命令记录与当前实例不匹配，未改动 T3");
        var instance = session.Instance(id);
        var config = instance["config"]!.AsObject();
        if (record.Original != null) config["binaryPath"] = record.Original;
        else config.Remove("binaryPath");
        if (!record.HadConfig && config.Count == 0) instance.Remove("config");
        return session.Save(id);
    }

    /// <summary>T3's settings file as it was read, together with the Codex providers that use the user's own client.</summary>
    sealed class Session
    {
        readonly byte[] original;
        readonly JsonObject root;

        internal string FilePath { get; } = T3Settings.RequireFilePath();
        internal List<(string Id, JsonObject Instance)> Codex { get; } = [];

        /// <summary>The provider that starts our launcher.</summary>
        internal string? Linked { get; }

        internal Session()
        {
            original = File.Exists(FilePath) ? File.ReadAllBytes(FilePath) : "{}"u8.ToArray();
            root = ReadRoot(WithoutMark(original));
            var instances = root["providerInstances"];
            if (root.ContainsKey("providerInstances") && instances is not JsonObject) throw new BridgeError("T3 现有供应商格式无法识别");
            foreach (var (id, value) in instances as JsonObject ?? new())
                if (value.Text("driver") == "codex" && value!["config"].Text("setupMode") != "managed") Codex.Add((id, value.AsObject()));
            Linked = Codex.FirstOrDefault(provider => IsLauncher(provider.Instance["config"].Text("binaryPath"))).Id;
        }

        internal JsonObject Instance(string id) => root["providerInstances"]![id]!.AsObject();

        internal State State => new(FilePath, Linked != null,
            Linked != null && T3Settings.EnabledSetting(Instance(Linked)) != false && File.Exists(Launcher) && File.Exists(RecordPath), Linked, false);

        /// <summary>
        /// Writes the changed provider. Everything else in the file keeps its exact text, and the file is left alone
        /// when T3 has written it in the meantime.
        /// </summary>
        internal State Save(string id)
        {
            var text = WithoutMark(original);
            var command = Instance(id)["config"].Text("binaryPath");
            var place = command == null ? null : JsonText.Find(text, "providerInstances", id, "config", "binaryPath");
            // Without an old value to replace, or a new one, the whole provider entry is written again.
            var updated = place is { } value
                ? JsonText.Replace(text, value, Json.Write(command))
                : JsonText.Replace(text, JsonText.Find(text, "providerInstances", id)!.Value, Json.Write(Instance(id)));
            if (!JsonNode.DeepEquals(root, ReadRoot(updated))) throw new BridgeError("T3 配置复核未通过");

            var draft = $"{FilePath}.bridge-{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(draft, [.. original[..^text.Length], .. updated]);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(draft, File.GetUnixFileMode(FilePath)); // Others may not be allowed to read it.
                if (LocalPath.IsLink(FilePath) || !File.ReadAllBytes(FilePath).SequenceEqual(original))
                    throw new BridgeError("T3 配置为链接或正在修改，请关闭 T3 后重试");
                File.Replace(draft, FilePath, null);
            }
            finally { File.Delete(draft); }
            return Read() with { Changed = true };
        }

        static byte[] WithoutMark(byte[] file) => file.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? file[Encoding.UTF8.Preamble.Length..] : file;

        static JsonObject ReadRoot(byte[] text)
        {
            try { return Json.Parse(TextFile.Utf8.GetString(text)); }
            catch (JsonException) { throw new BridgeError("T3 配置格式错误，未改动文件"); }
        }
    }
}
