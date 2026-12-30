namespace LinguaBridge;

/// <summary>
/// The commands behind <c>LinguaBridge.exe bridge</c>, for the installer, the .cmd files, the Orca plugin and scripts.
/// Except for the menu and translated text, each prints one JSON document, or an error and exit code 1.
/// </summary>
internal static class BridgeCommands
{
    const string Usage = """
        可用命令：
          status / init / autostart / clear / doctor / doctor-local / menu
          mode zh|off                             开启或关闭翻译
          languages [我的语言 发给AI的语言]           查看或设置语言，例如 languages zh en
          model default|模型ID [--allow-api]       切换翻译模型，接口模型需附加 --allow-api
          translate 语言代码                       翻译标准输入
          request                                 从标准输入读取 Orca 面板的一项请求（JSON）
          t3 status|prepare|start|launch|stop|connect|remove|providers
        """;

    internal static async Task Run(string[] command)
    {
        switch (command)
        {
            case ["engine"]:
                await TranslationEngine.Serve();
                break;
            case ["menu"]:
                await ManageMenu.Run();
                break;
            case ["t3", "serve"]:
                await new FrontendService().Serve();
                break;
            case ["t3", .. var action]:
                Print(await RunT3(action));
                break;
            case ["request"]:
                Print(await OrcaRequests.Handle(Json.Parse(await Console.In.ReadToEndAsync())));
                break;
            case ["translate", var language]:
                Console.Write(await Translate(language, await Console.In.ReadToEndAsync()));
                break;
            default:
                Print(await RunWithSettings(command, SettingsStore.Load()));
                break;
        }
    }

    static void Print(object result) => Console.WriteLine(Json.Write(result));

    static async Task<object> RunWithSettings(string[] command, Options options)
    {
        switch (command)
        {
            case [] or ["status"]:
                return Status(options);
            case ["init"]:
                if (!File.Exists(Install.Settings)) SettingsStore.Save(options);
                return Status(options);
            case ["autostart"]:
                var model = ModelProfile.Current(options);
                var (engine, frontend) = await ChatLauncher.WakeServices(options);
                return new { options.Mode, model = model.Label, ready = model.IsReady, options.Backend, engine, frontend };
            case ["mode", var mode]:
                return Status(Save(options, options with { Mode = mode }));
            case ["languages"]:
                return new { options.Languages.MyLanguage, options.Languages.AiLanguage, languages = Language.All };
            case ["languages", var mine, var ai]:
                return Status(Save(options, options.WithLanguages(mine, ai)));
            case ["clear"]:
                EncryptedFolder.Translations.RemoveFiles(all: true);
                return Status(options);
            case ["model", var id]:
                return Status(await ModelCatalog.Find(options, id).Activate(options, accepted: false));
            case ["model", var id, "--allow-api"]:
                return Status(await ModelCatalog.Find(options, id).Activate(options, accepted: true));
            case ["doctor"]:
                return await SelfCheck.Run(options);
            case ["doctor-local"]:
                return await SelfCheck.Run(options with { Backend = "local", ModelPath = "" });
            default:
                throw new BridgeError(Usage);
        }
    }

    static Options Save(Options before, Options after)
    {
        SettingsStore.Replace(before, after);
        return after;
    }

    /// <summary>The settings, and what was found on this computer.</summary>
    static object Status(Options options)
    {
        var model = ModelProfile.Current(options);
        return new
        {
            Install.Version, options.Mode, options.Backend, model = model.Label, modelId = model.Id, ready = model.IsReady,
            models = ModelCatalog.List(options).Select(entry => entry.Describe()),
            options.Languages.MyLanguage, options.Languages.AiLanguage, glossary = options.Terms, options.Languages.GlossaryPair,
            progress = options.TranslateProgress, originals = options.ShowOriginals, options.Cache, idle = options.IdleSeconds,
            codex = CodexClient.TryFind(options.CodexPath), agents = Agent.List(options), command = Install.Program, settings = Install.Settings
        };
    }

    static async Task<string> Translate(string language, string text)
    {
        var options = SettingsStore.Load();
        using var limit = options.Limit();
        return await new Translator(options).TranslateInto(language, text, limit.Token);
    }

    static async Task<object> RunT3(string[] action)
    {
        switch (action)
        {
            case [] or ["status"]:
                var state = T3Startup.Read();
                return new
                {
                    state.File, state.Connected, state.AutoStart, state.InstanceId, frontend = Install.Frontend, prepared = FrontendBuilder.IsReady,
                    running = FrontendService.IsRunning, desktopVersion = FrontendBuilder.T3Version, customFrontendSelected = T3Settings.UsesOurFrontend
                };
            case ["prepare"]:
                return FrontendBuilder.Build();
            case ["start"] or ["launch"]:
                await FrontendService.Start(openT3: action[0] == "launch");
                return new { running = true, folder = Install.Frontend };
            case ["stop"]:
                await FrontendService.Stop();
                return new { running = false };
            case ["connect"]:
                return T3Startup.Connect();
            case ["remove"]:
                return T3Startup.Disconnect();
            case ["providers"]:
                return T3Settings.Providers();
            default:
                throw new BridgeError(Usage);
        }
    }
}
