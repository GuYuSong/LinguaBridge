using System.Diagnostics;
using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>The client behind Grok Build in T3, with a test in its place. It answers like version 2026.11.22 for Windows.</summary>
[TestClass]
internal sealed class GrokBuildTests
{
    readonly LineSource client = new();
    readonly LineSink toClient = new();
    string folder = "";

    ProviderConnection Connection => new(client, toClient, folder);

    [TestInitialize]
    public void CreateFolder() => folder = Directory.CreateTempSubdirectory("LinguaBridge-tests-").FullName;

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(folder, recursive: true);

    // ---- finding it

    [TestMethod]
    public void Newest_complete_version_is_run_without_the_scripts()
    {
        Install("2026.9.30-aaaaaaa", "2026.11.22-e9042b2", "2026.11.3-fffffff");
        Install(isComplete: false, "2026.12.29-c9d2c23");
        Install("2026.12.30-c9d2c23.new", "2026.12.30-c9d2c23.previous");
        var route = CursorClient.Find([Path.Combine(folder, "missing"), folder]);
        var version = Path.Combine(folder, "versions", "2026.11.22-e9042b2");
        Assert.AreEqual(new ProviderRoute(ClientKind.Cursor, Path.Combine(version, "node.exe"), Script: Path.Combine(version, "index.js")), route);
        Assert.AreEqual($"{route.Script} --disable-auto-update acp", string.Join(" ", AgentProvider.Command(route).ArgumentList));
    }

    [TestMethod]
    public void Later_build_of_the_same_day_is_newer()
    {
        Install("2026.12.29-08-30-00-ffffff0", "2026.12.29-17-05-00-0000001", "2026.12.29-aaaaaaa");
        Assert.Contains("2026.12.29-17-05-00-0000001", CursorClient.Find([folder]).Program);
    }

    [TestMethod]
    public void Program_of_another_maker_is_not_taken_for_it()
    {
        File.WriteAllText(Path.Combine(folder, "agent.exe"), "");
        Assert.Contains("cursor-agent", Assert.ThrowsExactly<BridgeError>(() => CursorClient.Find([folder])).Message);
    }

    // ---- its settings

    [TestMethod]
    public void Settings_of_the_user_stay_as_they_are()
    {
        const string settings = """{"version":1,"authInfo":{"activeTeamId":7},"network":{"useHttp1ForAgent":true},"approvalMode":"unrestricted","selectedModel":{"modelId":"composer-2","parameters":[]}}""";
        var file = Path.Combine(folder, "cli-config.json");
        File.WriteAllText(file, settings);
        var command = new ProcessStartInfo("node.exe");
        string own;
        using (new CursorFolder(folder, command))
        {
            own = command.Environment["CURSOR_CONFIG_DIR"]!;
            Assert.AreEqual(own, command.Environment["CURSOR_DATA_DIR"]);
            var used = Json.Parse(File.ReadAllText(Path.Combine(own, "cli-config.json")));
            Assert.AreEqual("""{"activeTeamId":7} {"useHttp1ForAgent":true}""", $"{used["authInfo"]!.ToJsonString()} {used["network"]!.ToJsonString()}");
            Assert.IsNull(used["approvalMode"] ?? used["selectedModel"]);
            File.WriteAllText(Path.Combine(own, "cli-config.json"), "{}");
        }
        Assert.IsFalse(Directory.Exists(own));
        Assert.AreEqual(settings, File.ReadAllText(file));
    }

    [TestMethod]
    public void Client_that_was_never_used_has_no_settings_yet()
    {
        using var own = new CursorFolder(Path.Combine(folder, "missing"), new ProcessStartInfo("node.exe"));
    }

    // ---- talking to it

    [TestMethod]
    public async Task Translates_with_the_chosen_model_and_the_least_effort()
    {
        var asking = Ask("grok-4.7");
        await Answer("initialize", new { protocolVersion = 1, agentCapabilities = new { sessionCapabilities = new { list = new { } } } });
        await Answer("session/new", new
        {
            sessionId = "s", modes = new { currentModeId = "agent", availableModes = new[] { new { id = "agent" }, new { id = "plan" }, new { id = "ask" } } },
            configOptions = Options("composer-2")
        });
        await Answer("session/set_mode", new { });
        await Answer("session/set_config_option", new { configOptions = Options("grok-4.7") }, "model");
        await Answer("session/set_config_option", new { configOptions = Options("grok-4.7") }, "thinking");
        await Answer("session/set_config_option", new { configOptions = Options("grok-4.7") }, "effort");
        var prompt = await toClient.Wait(message => message.Text("method") == "session/prompt");
        client.Send(new
        {
            jsonrpc = "2.0", method = "session/update",
            @params = new { sessionId = "s", update = new { sessionUpdate = "agent_message_chunk", content = new { type = "text", text = "Hello" } } }
        });
        client.Send(new { jsonrpc = "2.0", id = (int)prompt["id"]!, result = new { stopReason = "end_turn" } });
        Assert.AreEqual("Hello", await asking);

        // Without this, the client only knows names such as "grok-4.7[effort=high]", which neither T3 nor Orca uses.
        Assert.IsTrue(Sent("initialize").Single()["clientCapabilities"]?["_meta"].Flag("parameterizedModelPicker"));
        Assert.AreEqual("ask", Sent("session/set_mode").Single().Text("modeId"));
        Assert.AreEqual("model=grok-4.7 thinking=false effort=low",
            string.Join(" ", Sent("session/set_config_option").Select(option => $"{option.Text("configId")}={option.Text("value")}")));
    }

    [TestMethod]
    public async Task Automatic_choice_of_the_model_has_another_name_in_T3()
    {
        _ = Ask("auto");
        await Answer("initialize", new { });
        await Answer("session/new", new { sessionId = "s", configOptions = Options("composer-2") });
        var choice = await toClient.Wait(message => message.Text("method") == "session/set_config_option");
        Assert.AreEqual("default", choice["params"].Text("value"));
        client.End();
    }

    [TestMethod]
    public async Task Missing_sign_in_tells_what_to_do()
    {
        var asking = Ask("grok-4.7");
        await Answer("initialize", new { });
        var request = await toClient.Wait(message => message.Text("method") == "session/new");
        client.Send(new { jsonrpc = "2.0", id = (int)request["id"]!, error = new { code = -32000, message = "Authentication required" } });
        Assert.AreEqual(CursorClient.SignInMissing, (await Assert.ThrowsExactlyAsync<BridgeError>(() => asking)).Message);
    }

    [TestMethod]
    public async Task Connecting_signs_in_before_it_lists_the_models()
    {
        var connecting = CursorClient.Connect(Connection, default);
        await Answer("initialize", new { });
        var signIn = await Answer("authenticate", new { });
        Assert.AreEqual("cursor_login", signIn["params"].Text("methodId"));
        await Answer("cursor/list_available_models", new { models = new[] { new { value = "grok-4.7", name = "Grok 4.7" } } });
        Assert.AreEqual("grok-4.7", (await connecting).Single().Text("value"));
    }

    // ----

    void Install(params string[] versions) => Install(isComplete: true, versions);

    void Install(bool isComplete, params string[] versions)
    {
        File.WriteAllText(Path.Combine(folder, "cursor-agent.cmd"), "");
        foreach (var version in versions)
        {
            var path = Directory.CreateDirectory(Path.Combine(folder, "versions", version)).FullName;
            File.WriteAllText(Path.Combine(path, "node.exe"), "");
            if (isComplete) File.WriteAllText(Path.Combine(path, "index.js"), "");
        }
    }

    async Task<string> Ask(string model)
    {
        var provider = new AgentProvider(ClientKind.Cursor, model, Connection);
        await provider.Open(default);
        return await provider.Ask("Hallo", default);
    }

    /// <summary>Waits for a request and answers it. Of several with the same method, the option tells which one is meant.</summary>
    async Task<JsonNode> Answer(string method, object result, string? option = null)
    {
        var request = await toClient.Wait(message => message.Text("method") == method && (option == null || message["params"].Text("configId") == option));
        client.Send(new { jsonrpc = "2.0", id = (int)request["id"]!, result });
        return request;
    }

    IEnumerable<JsonNode> Sent(string method) => toClient.Messages.Where(message => message.Text("method") == method).Select(message => message["params"]!);

    static object[] Options(string model) =>
    [
        new { id = "mode", category = "mode", currentValue = "agent", options = Values("agent", "plan", "ask") },
        new { id = "model", category = "model", currentValue = model, options = Values("default", "composer-2", "grok-4.7") },
        new { id = "context", category = "model_config", currentValue = "200k", options = Values("200k", "500k") },
        new { id = "thinking", category = "thought_level", currentValue = "true", options = Values("false", "true") },
        new { id = "effort", category = "thought_level", currentValue = "high", options = Values("low", "medium", "high") }
    ];

    static object[] Values(params string[] values) => [.. values.Select(value => new { value, name = value })];
}
