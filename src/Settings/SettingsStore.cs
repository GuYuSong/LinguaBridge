using System.Text.Json;

namespace LinguaBridge;

/// <summary>Reads and writes the settings that T3, Orca and the console menu change independently of each other.</summary>
internal static class SettingsStore
{
    internal static Options Load()
    {
        var file = Install.Settings;
        try
        {
            var options = File.Exists(file)
                ? JsonSerializer.Deserialize<Options>(Read(file), Json.Editable) ?? throw new JsonException()
                : new Options();
            file = Install.Languages;
            return (options with { Languages = LanguagePreferences.Load() }).Validate();
        }
        catch (JsonException error)
        {
            throw new BridgeError($"{Path.GetFileName(file)} 格式错误，请检查第 {(error.LineNumber ?? 0) + 1} 行");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BridgeError($"{Path.GetFileName(file)} 正被其他程序使用，请稍后重试");
        }
    }

    /// <summary>An editor can have the file open for a moment.</summary>
    internal static string Read(string file) => TextFile.Retry(() => File.ReadAllText(file));

    internal static void Save(Options options) =>
        TextFile.Save(Install.Settings, JsonSerializer.Serialize(options.Validate(), Json.Editable));

    /// <summary>Saves a change, unless someone else has changed the settings since <paramref name="before"/> was read.</summary>
    internal static void Replace(Options before, Options after)
    {
        using var turn = Gate.Wait("LinguaBridge-Settings-" + Fingerprint.OfText(Install.Home), 3000) ?? throw new BridgeError("另一个窗口正在保存，请稍后重试");
        var current = Load();
        if (!SameSettings(current, before) || !SameLanguages(current, before))
            throw new BridgeError("设置已在别处更新，请刷新后重试");
        after.Validate();
        if (SameLanguages(before, after))
        {
            if (!SameSettings(before, after)) Save(after);
            return;
        }
        // Two files cannot be replaced in one step, so a change may only concern one of them.
        if (!SameSettings(before, after)) throw new BridgeError("请将语言或术语与其他设置分别保存");
        TextFile.Save(Install.Languages, JsonSerializer.Serialize(after.Languages, Json.Editable));
    }

    static bool SameSettings(Options left, Options right) => Json.Write(left) == Json.Write(right);

    static bool SameLanguages(Options left, Options right) => Json.Write(left.Languages) == Json.Write(right.Languages);
}
