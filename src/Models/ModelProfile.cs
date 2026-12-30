using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// One model that can translate. Clients only ever see its ID and labels.
/// Its address, key variable and file path come from a person at this computer.
/// </summary>
internal sealed record ModelProfile(string Backend, string Path = "", string Url = "", string Model = "", string KeyEnv = "")
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HostModel? Host { get; init; }

    /// <summary>Why the client that offers this model does not allow it right now.</summary>
    [JsonIgnore] internal string? Unavailable { get; init; }

    /// <summary>See <see cref="HostModel.AccountOn"/>. Only set in a catalog.</summary>
    [JsonIgnore] internal string? Account { get; init; }

    internal static ModelProfile Default => Local(Install.DefaultModel);
    internal static ModelProfile Local(string path) => new("local", path);
    internal static ModelProfile Http(string url, string model, string keyVariable) => new("openai", "", url, model, keyVariable);
    internal static ModelProfile Provider(HostModel host, string? unavailable = null) => new("host") { Host = host, Unavailable = unavailable };

    internal static ModelProfile Current(Options options) => options.Backend switch
    {
        "local" => Local(options.LocalModel),
        "host" => Provider(options.HostSelection ?? throw new BridgeError("请重新选择翻译模型")),
        _ => Http(options.ApiUrl, options.ApiModel, options.ApiKeyEnv)
    };

    internal bool IsLocal => Backend == "local";
    internal bool IsDefault => IsLocal && LocalPath.Same(Path, Install.DefaultModel);

    internal string Id => Host?.Id ?? (IsDefault
        ? "default"
        : Fingerprint.Of(IsLocal ? this with { Path = System.IO.Path.GetFullPath(Path).ToUpperInvariant() } : this));

    internal string Label => Host?.Label ?? (IsDefault ? "Hy-MT3 · 1.8B Q8（默认）"
        : IsLocal ? System.IO.Path.GetFileNameWithoutExtension(Path)
        : Model + " · " + new Uri(Url).Authority);

    internal bool IsReady => Host != null ? Unavailable == null && Host.LookUp().Problem == null
        : IsLocal ? File.Exists(Install.LlamaServer) && IsGguf(Path)
        : new Uri(Url).IsLoopback || ReadKey(KeyEnv) != null;

    /// <summary>
    /// The key in an environment variable, or null. Orca starts its plugins without most variables, so one that is
    /// set permanently is also read from the Windows settings.
    /// </summary>
    internal static string? ReadKey(string? variable) => string.IsNullOrEmpty(variable) ? null
        : new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine }
            .Select(target => Environment.GetEnvironmentVariable(variable, target)).FirstOrDefault(key => !string.IsNullOrWhiteSpace(key));

    static bool IsGguf(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            Span<byte> header = stackalloc byte[4];
            return file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length && header.SequenceEqual("GGUF"u8);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>What a client gets to know about this model.</summary>
    /// <param name="fromCatalog">The model comes from a catalog that has already checked every provider once.</param>
    internal object Describe(bool fromCatalog = false)
    {
        var (route, problem) = fromCatalog || Host == null ? (null, null) : Host.LookUp();
        var reason = Unavailable ?? problem;
        return new
        {
            Id, Label, Backend, ready = Host == null ? IsReady : reason == null,
            Host?.Source, Host?.Instance, Host?.Driver, Host?.Provider, Host?.Name, Host?.Slug, reason, account = Account ?? Host?.AccountOn(route)
        };
    }

    internal ModelProfile Validate()
    {
        if (Backend == "host")
        {
            if (Host is not { IsValid: true }) throw new BridgeError("翻译模型标识无效，请重新选择");
        }
        else if (Host != null) throw new BridgeError("翻译模型类型不匹配");
        else if (IsLocal) ValidateFile();
        else ValidateInterface();
        return this;
    }

    void ValidateFile()
    {
        if (!LocalPath.IsLocal(Path) || Path.Any(char.IsControl) || Path[2..].Contains(':')
            || !Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            throw new BridgeError("请输入本机 GGUF 文件的绝对路径");
    }

    void ValidateInterface()
    {
        if (Backend != "openai" || !Uri.TryCreate(Url, UriKind.Absolute, out var url)
            || url.Scheme != "https" && !(url.Scheme == "http" && url.IsLoopback)
            || url.UserInfo != "" || url.Query != "" || url.Fragment != ""
            || string.IsNullOrWhiteSpace(Model) || Model.Length > 240 || Model.Any(char.IsControl))
            throw new BridgeError("请设置 HTTPS 或本机 HTTP 的完整 Chat Completions 地址和模型名");
        if (!(url.IsLoopback && KeyEnv == "") && !Regex.IsMatch(KeyEnv ?? "", @"\A[A-Za-z_][A-Za-z_0-9]{0,127}\z"))
            throw new BridgeError("只能填写密钥的环境变量名，不能填写密钥");
    }

    /// <summary>Makes this the translation model, after a short test in both directions has succeeded.</summary>
    /// <param name="options">The settings the choice was made with.</param>
    /// <param name="accepted">The user agreed that text goes to this service. Not needed for a local file.</param>
    /// <param name="cancel">Stops the test and keeps the current model.</param>
    internal async Task<Options> Activate(Options options, bool accepted, CancellationToken cancel = default)
    {
        Validate();
        if (Unavailable != null) throw new BridgeError(Unavailable);
        if (!IsLocal && !accepted) throw new BridgeError("切换到翻译接口前请确认会发送对话正文");
        if (IsLocal && !File.Exists(Path)) throw new BridgeError("找不到所选 GGUF 文件");
        if (IsLocal && !IsGguf(Path)) throw new BridgeError("所选文件不是可读取的 GGUF 模型");

        var updated = (options with
        {
            Backend = Backend,
            HostSelection = Host,
            ModelPath = IsLocal && !IsDefault ? Path : "",
            ApiUrl = Url,
            ApiModel = Model,
            ApiKeyEnv = Backend == "openai" ? KeyEnv : Install.DefaultKeyVariable,
            TranslationModels = options.TranslationModels.Append(Current(options)).Append(this)
                .Where(model => model.NeedsSaving).DistinctBy(model => model.Id).ToList()
        }).Validate();
        await SelfCheck.Run(updated, cancel);
        cancel.ThrowIfCancellationRequested();
        SettingsStore.Replace(options, updated);
        return updated;
    }

    /// <summary>The default model, provider models and files in the models folder are found again without an entry.</summary>
    bool NeedsSaving => Host == null && !IsDefault && !(IsLocal && LocalPath.Same(System.IO.Path.GetDirectoryName(Path), Install.Models));
}
