using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>
/// A model that belongs to a provider in T3 or Orca. Only its identity is stored. Sign-in and commands stay with the provider.
/// </summary>
/// <param name="Source">"t3" or "orca", or "client" when the provider's client has listed it itself.</param>
/// <param name="Instance">The provider instance in that program, or the client.</param>
/// <param name="Driver">The kind of client behind it.</param>
/// <param name="Provider">The display name of the provider.</param>
/// <param name="Slug">The model ID the client understands.</param>
/// <param name="Name">The display name of the model.</param>
/// <param name="Route">Fingerprint of the instance's configuration when the model was chosen, see <see cref="ConfigurationOf"/>.</param>
internal sealed record HostModel(string Source, string Instance, string Driver, string Provider, string Slug, string Name, string Route)
{
    internal string Id => Fingerprint.Of(new { Source, Instance, Driver, Slug, Route });
    internal string Label => Provider + " · " + Name;

    /// <summary>Whether its client can only answer one request, see <see cref="ClaudeProvider"/> and <see cref="PiProvider"/>.</summary>
    internal bool NeedsProcess => Driver is "claudeAgent" or "claude" or "cage" or "pi";

    internal bool IsValid => Source is "t3" or "orca" or "client" && IsText(Instance, 256) && IsText(Driver, 80)
        && IsText(Provider, 180) && IsText(Slug, 512) && IsText(Name, 256) && Slug[0] != '-' && Slug == Slug.Trim()
        && Route is { Length: 24 } && Route.All(Uri.IsHexDigit);

    internal static bool IsText(string? text, int limit) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= limit && !text.Any(char.IsControl);

    /// <summary>The client and account behind the model, or why it cannot translate at the moment.</summary>
    internal (ProviderRoute? Route, string? Problem) LookUp()
    {
        try { return (ProviderRoute.Resolve(this), null); }
        catch (BridgeError error) { return (null, error.Message); }
        catch { return (null, "无法读取此实例的配置"); }
    }

    /// <summary>The same for a model that T3 and Orca both offer with the same account.</summary>
    internal string? AccountOn(ProviderRoute? route) =>
        route == null ? null : Fingerprint.Of(new { client = route.Client.ToString(), route.AccountFolder, Slug });

    /// <summary>
    /// Fingerprint of everything that decides which program and account a request would use.
    /// A chosen model stops working when this changes, so that text never goes to another account unnoticed.
    /// </summary>
    internal static string ConfigurationOf(JsonObject? instance, Options options, string driver)
    {
        if (instance == null)
            return Fingerprint.Of(new { driver, exe = driver == "codex" ? options.CodexPath : options.AgentPaths.GetValueOrDefault(driver) });
        var config = instance["config"];
        var binary = config.Text("binaryPath");
        if (T3Startup.IsLauncher(binary)) binary = T3Startup.NativeCodex(binary);
        return Fingerprint.Of(new
        {
            driver, binary, home = config.Text("homePath"), shadow = config.Text("shadowHomePath"),
            setup = config.Text("setupMode"), args = config.Text("launchArgs"), environment = instance["environment"]
        });
    }
}
