namespace LinguaBridge;

/// <summary>The console menu behind 管理翻译.cmd and 管理翻译.command. It works without T3 and Orca, and is the way back when one of them does not start.</summary>
internal static class ManageMenu
{
    internal static async Task Run()
    {
        while (true)
        {
            var options = SettingsStore.Load();
            ShowOverview(options);
            if (Ask("\n   输入编号并回车") is not { } choice || choice == "0") return;
            try { await Carry(choice.ToUpperInvariant(), options); }
            catch (Exception error) { Show(BridgeError.Describe(error), ConsoleColor.Yellow); }
        }
    }

    static void ShowOverview(Options options)
    {
        var model = ModelProfile.Current(options);
        var languages = options.Languages;
        var isReady = model.IsReady;
        Show("");
        Show($"{Install.Product} {Install.Version}   /   T3 Code · Orca", ConsoleColor.Cyan);
        Show("──────────────────────────────────────────", ConsoleColor.DarkGray);
        Show($"{(options.Enabled ? $"{languages.Mine.Name} ⇄ {languages.Ai.Name}" : "直发")}   ·   {model.Label}   ·   {(isReady ? "已配置" : "待配置")}",
            isReady ? ConsoleColor.Green : ConsoleColor.Yellow);
        Show("T3 Code   " + (!options.Enabled ? "按原样收发" : options.ShowOriginals ? "点击回复栏的翻译图标查看原文" : "仅显示译文"), ConsoleColor.DarkCyan);
        Show("");
        Show("1   开启翻译          3   关闭翻译");
        Show("4   双向自检          5   译文预览          6   清空译文缓存");
        Show("T   检查 T3 连接      P   查看供应商        S   停止 T3 服务");
        Show("7   接入随应用启动    8   还原启动命令    9   查看接入路径");
        Show($"M   切换翻译模型      F   原文图标 {(options.ShowOriginals ? "[开]" : "[关]")}       A   Orca 命令");
        Show("0   退出");
        Show($"T3 本机服务   {(FrontendService.IsRunning ? "运行中" : "未运行")}   ·   "
            + (T3Settings.UsesOurFrontend ? "已选择翻译前端" : "未选择翻译前端，按 9 查看接入方法"), ConsoleColor.DarkGray);
    }

    static async Task Carry(string choice, Options options)
    {
        switch (choice)
        {
            case "1" or "3":
                SettingsStore.Replace(options, options with { Mode = choice == "1" ? "zh" : "off" });
                Show("已保存。下次发消息时生效。", ConsoleColor.Green);
                break;
            case "4":
                Show(options.Backend == "local" ? "正在加载本机翻译模型…" : "将使用已配置的翻译接口测试两条示例。");
                var report = await SelfCheck.Run(options);
                Show($"{report.Sent}\n   {report.Received}\n   两个方向均已通过，共 {report.Ms} 毫秒。", ConsoleColor.Green);
                break;
            case "5":
                await Preview(options);
                break;
            case "6" when Confirm("只清除本机译文缓存，你的原文和聊天记录都会保留。"):
                EncryptedFolder.Translations.RemoveFiles(all: true);
                Show("已清除磁盘缓存。");
                break;
            case "7":
                Show("使用现有 Codex 命令启动翻译服务，编程消息由原版 Codex 处理。");
                T3Startup.Connect();
                ShowT3();
                break;
            case "8" when Confirm("恢复原版 Codex 命令，将取消 T3 随应用启动。请先结束相关任务。"):
                T3Startup.Disconnect();
                Show("已经还原启动命令。");
                break;
            case "9":
                Show("Orca 设置 → Agents → Codex → Command\n   " + Install.InBin(Install.CodexCommand));
                Show("Orca 设置 → Plugins → 从文件夹添加\n   " + Install.OrcaPlugin);
                Show("共享配置\n   " + Install.Settings);
                ShowT3();
                break;
            case "T":
                await FrontendService.Start();
                Show("本机服务已启动。", ConsoleColor.Green);
                ShowT3();
                break;
            case "S":
                await FrontendService.Stop();
                Show("T3 服务已停止。下次启动客户端、检测桥接命令或重新连接时会自动启动。");
                break;
            case "P":
                ShowProviders();
                break;
            case "F":
                SettingsStore.Replace(options, options with { ShowOriginals = !options.ShowOriginals });
                Show(options.ShowOriginals ? "仅显示译文。" : "T3 和 Orca 可查看发给 AI 的内容和回复原文。", ConsoleColor.Green);
                break;
            case "M":
                await ChooseModel(options);
                break;
            case "A":
                ChooseProgram(options);
                break;
            case not ("6" or "8"):
                Show("请输入上方的编号或字母。");
                break;
        }
    }

    static async Task Preview(Options options)
    {
        var languages = options.Languages;
        Show(options.Backend == "local" ? "仅调用本地模型，不发给 Codex。" : "本段文字会发送到已配置的翻译接口。");
        var target = Ask($"   1 译成{languages.Ai.Name}，2 译成{languages.Mine.Name}") == "2" ? languages.MyLanguage : languages.AiLanguage;
        if (Ask("   输入一行原文") is not { Length: > 0 } text) return;
        using var limit = options.Limit();
        Show(await new Translator(options).TranslateInto(target, text, limit.Token), ConsoleColor.Cyan);
    }

    static void ShowProviders()
    {
        Show("\n   本机 T3 供应商   ·   以 T3 显示的登录状态为准", ConsoleColor.Cyan);
        var providers = T3Settings.Providers();
        foreach (var provider in providers) Show($"{provider.Name}   ·   {provider.Kind}   ·   {provider.State}   [{provider.Id}]");
        foreach (var kind in (string[])["Antigravity", "ChatGPT", "Grok Build", "Cage", "Claude", "Codex"])
            if (providers.All(provider => provider.Kind != kind)) Show($"{kind}   ·   尚未单独配置", ConsoleColor.DarkGray);
        Show("新增实例随 T3 的会话选择生效，不复制账号。");
    }

    static void ShowT3()
    {
        var state = T3Startup.Read();
        Show("T3 随应用启动   " + (state.AutoStart ? "已接入原生 Codex，点击「文/A」控制翻译"
            : state.Connected ? "未启用，请检查原生 Codex 命令" : "未接入，可按 7 接入已有 Codex 实例"), state.AutoStart ? ConsoleColor.Green : ConsoleColor.Yellow);
        Show("T3 自定义前端   " + Install.Frontend, ConsoleColor.Cyan);
        if (!T3Settings.UsesOurFrontend)
        {
            Show(T3App.MenuHint + "选择 View → Use Custom Frontend…，粘贴上面的目录。");
            Show("核对路径后选择 Trust and Use。T3 会记住你的选择。", ConsoleColor.Yellow);
        }
        Show("新会话直接选择原来的编程供应商，点回复箭头旁的翻译图标查看原文。");
        Show("选择 View → Restore Bundled Frontend 可切回原版。");
    }

    static void ChooseProgram(Options options)
    {
        var agents = Agent.List(options);
        Show("\n   Orca 设置 → Agents → 对应工具 → Command", ConsoleColor.Cyan);
        Show("将以下桥接命令填到对应工具。保留原有参数和权限。Cage 仅用于独立的 Claude 兼容配置。");
        for (var i = 0; i < agents.Count; i++)
        {
            Show($"{i + 1}   {agents[i].Label}   ·   {(agents[i].Available ? "找到启动程序" : "未找到启动程序")}");
            Show("    " + agents[i].Command, ConsoleColor.DarkCyan);
        }
        if (!int.TryParse(Ask("   需要指定原版程序时输入编号，回车返回"), out var number) || number < 1 || number > agents.Count) return;
        if (AskPath("   原版程序的完整路径，输入 - 恢复自动查找，回车取消") is not { Length: > 0 } path) return;
        Agent.SetProgram(options, agents[number - 1].Id, path == "-" ? "" : path);
        Show("已保存，新开的 Chat 会话生效。", ConsoleColor.Green);
    }

    static async Task ChooseModel(Options options)
    {
        Directory.CreateDirectory(Install.Models);
        Show("\n   翻译模型   ·   不会切换编程供应商", ConsoleColor.Cyan);
        var models = ModelCatalog.List(options);
        var current = ModelProfile.Current(options).Id;
        for (var i = 0; i < models.Count; i++)
        {
            var isCurrent = models[i].Id == current;
            Show($"{i + 1,2}  {models[i].Label}  {(models[i].IsLocal ? "本机" : "接口")}{(models[i].IsReady ? "" : " · 待配置")}{(isCurrent ? " · 正在使用" : "")}",
                isCurrent ? ConsoleColor.Green : ConsoleColor.Gray);
        }
        Show("L   选择本机 GGUF 文件       A   添加兼容 OpenAI 的翻译接口");
        Show("也可将可信的对话模型放到 " + Install.Models + " 后刷新列表。", ConsoleColor.DarkGray);

        ModelProfile? model;
        switch (Ask("   输入编号，回车返回")?.ToUpperInvariant())
        {
            case null or "" or "0":
                return;
            case "L":
                model = AskPath("   GGUF 完整路径") is { Length: > 0 } path ? ModelProfile.Local(path).Validate() : null;
                break;
            case "A":
                model = AskInterface();
                break;
            case var choice:
                model = int.TryParse(choice, out var number) && number > 0 && number <= models.Count ? models[number - 1] : throw new BridgeError("无此选项");
                break;
        }
        if (model == null) return;
        if (!model.IsLocal)
        {
            Show("接口 " + model.Label + " 会收到测试样例及后续待翻译的正文，可能产生费用。", ConsoleColor.Yellow);
            if (!LocalPath.Same(Ask("   输入 Y 允许并切换"), "Y")) return;
        }
        Show("正在测试两个翻译方向，成功后保存。");
        await model.Activate(options, accepted: true);
        Show($"已切换到 {model.Label}，下轮对话生效。", ConsoleColor.Green);
    }

    static ModelProfile? AskInterface()
    {
        if (Ask("   完整接口地址（含 /v1/chat/completions）") is not { Length: > 0 } url) return null;
        var name = Ask("   翻译模型 ID") ?? "";
        var keyVariable = Ask("   密钥环境变量名，切勿输入密钥。本机无密钥可留空") ?? "";
        return ModelProfile.Http(url, name, keyVariable).Validate();
    }

    static void Show(string text, ConsoleColor color = ConsoleColor.Gray)
    {
        Console.ForegroundColor = color;
        Console.WriteLine(text == "" || text.StartsWith('\n') ? text : "   " + text);
        Console.ResetColor();
    }

    /// <summary>Returns null when the input has ended.</summary>
    static string? Ask(string question)
    {
        Console.Write(question + "  >  ");
        return Console.ReadLine()?.Trim();
    }

    static string? AskPath(string question) => Ask(question)?.Trim('"');

    static bool Confirm(string consequence) => LocalPath.Same(Ask($"   {consequence}输入 Y 确认"), "Y");
}
