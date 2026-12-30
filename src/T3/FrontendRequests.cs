using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>What T3's window asks for: the translations of its chat messages, and everything its 文/A panel can do.</summary>
internal sealed class FrontendRequests
{
    readonly TurnTranslations turns = new();

    internal async Task<object> Handle(JsonObject request, CancellationToken cancel)
    {
        var operation = PanelRequests.Text(request, "op");
        var options = SettingsStore.Load();
        if (!options.Enabled && turns.IsActive) turns.Forget(); // Orca or the console menu has turned translation off.
        if (operation is "send" or "user" or "reply" or "inquiry" or "suggestion") return await turns.Handle(operation, request, options, cancel);
        if (operation == "prepare") return new { ready = await TranslationEngine.Wake(options) };

        var answer = await PanelRequests.Handle(request, options, cancel);
        if (operation == "clear") turns.ClearCache();
        if (operation is "mode" or "settings" && !SettingsStore.Load().Enabled) turns.Forget();
        return answer;
    }
}
