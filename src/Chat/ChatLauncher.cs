using System.Diagnostics;

namespace LinguaBridge;

/// <summary>Runs in place of a native tool: starts the original with the same arguments and, for a chat, translates in between.</summary>
internal static class ChatLauncher
{
    /// <summary>Starts the helpers for the first message ahead of time. Without Orca or T3 installed, the other one still works.</summary>
    internal static async Task<(bool Engine, bool Frontend)> WakeServices(Options? options)
    {
        var engine = Try(() => options == null ? Task.FromResult(false) : TranslationEngine.Wake(options));
        var frontend = Try(() => FrontendBuilder.SupportsInstalledT3 && FrontendBuilder.IsReady ? FrontendService.EnsureRunning() : Task.FromResult(false));
        return (await engine, await frontend);

        static async Task<bool> Try(Func<Task<bool>> start)
        {
            try { return await start(); }
            catch { return false; }
        }
    }

    internal static async Task<int> Run(string[] arguments)
    {
        // Signing in and version checks have to work with a half-edited settings file too.
        // A chat then reports the error with the first message, instead of sending it untranslated.
        Options? options = null;
        try { options = SettingsStore.Load(); }
        catch (BridgeError) { }

        var isT3 = T3Startup.IsLauncher(Install.Program);
        var agent = Agent.Current;
        var isChat = agent?.IsChat(arguments) ?? IsCodexServer(arguments);
        // T3 and Orca check their tools with --version when they start, which is the earliest sign that we will be needed.
        if ((isChat || arguments is ["--version" or "-V" or "-v"]) && File.Exists(Install.Settings))
            await Task.WhenAny(WakeServices(options), Task.Delay(1200));

        var program = isT3 ? T3Startup.NativeCodex(Install.Program)
            : agent != null ? agent.FindProgram(options ?? SettingsStore.Load())
            : CodexClient.Find(options?.CodexPath);
        // T3 translates in its frontend. Every other chat runs through us, because translation can be turned on while it is open.
        var translates = isChat && !isT3;
        var start = new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false, CreateNoWindow = translates, RedirectStandardInput = translates, RedirectStandardOutput = translates,
            StandardInputEncoding = translates ? TextFile.Utf8 : null, StandardOutputEncoding = translates ? TextFile.Utf8 : null
        };
        using var process = Process.Start(start) ?? throw new BridgeError("无法启动原版编程工具");
        using var job = ProcessJob.Attach(process, freeDescendants: true);
        if (translates) return await Translate(process, agent);
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    static async Task<int> Translate(Process process, Agent? agent)
    {
        StandardStreams.KeepPrivate();
        using var closing = new CancellationTokenSource();
        using var input = new StreamReader(Console.OpenStandardInput(), TextFile.Utf8, false, 65_536);
        var output = new StreamWriter(Console.OpenStandardOutput(), TextFile.Utf8, 65_536) { NewLine = "\n", AutoFlush = true };
        process.StandardInput.NewLine = "\n";
        using var originals = new Originals();
        ChatAdapter adapter = agent?.Id switch
        {
            null => new CodexAdapter(process.StandardInput, output, originals, closing.Token),
            "claude" or "cage" => new ClaudeAdapter(process.StandardInput, output, originals, closing.Token),
            _ => new AcpAdapter(process.StandardInput, output, originals, closing.Token)
        };
        using var watch = SettingsWatch.Start(adapter.Follow);
        var fromClient = Task.Run(() => adapter.ReadClient(input));
        var fromAgent = Task.Run(() => adapter.ReadAgent(process.StandardOutput));
        var exit = process.WaitForExitAsync();
        try
        {
            var first = await Task.WhenAny(fromClient, fromAgent, exit);
            await first;
            // Closing its input asks the tool to finish what it is doing and end.
            if (first != exit && !process.HasExited) process.StandardInput.Close();
            await exit.WaitAsync(TimeSpan.FromSeconds(10));
            // Deliver the last messages, however long they take to translate. A program the tool has started can keep this pipe open,
            // so do not wait for its end.
            while (await Task.WhenAny(fromAgent, Task.Delay(700)) != fromAgent && adapter.IsBusy) { }
            if (fromAgent.IsCompleted) await fromAgent;
            return process.ExitCode;
        }
        catch (TimeoutException) { return 1; }
        catch (IOException) { return process.HasExited ? process.ExitCode : 1; }
        finally
        {
            closing.Cancel();
            adapter.Stop();
            ProcessJob.End(process);
        }
    }

    /// <summary>Whether these arguments start the Codex app-server on standard input and output.</summary>
    static bool IsCodexServer(string[] arguments)
    {
        var position = 0;
        for (; position < arguments.Length && arguments[position] != "app-server"; position++)
        {
            if (arguments[position] is "-c" or "--config" or "--enable" or "--disable" or "--profile" or "-p" or "--cd" or "-C") position++;
            else if (!arguments[position].StartsWith('-')) return false;
        }
        if (position >= arguments.Length) return false;
        for (position++; position < arguments.Length; position++)
            switch (arguments[position])
            {
                case "help" or "generate-ts" or "generate-json-schema" or "daemon" or "proxy" or "--help" or "-h"
                    or "--startup-oauth" or "--startup-sign-out" or "--print-startup-config":
                    return false;
                case "--listen" when arguments.ElementAtOrDefault(position + 1) != "stdio://":
                    return false;
                case var option when option.StartsWith("--listen=") && option != "--listen=stdio://":
                    return false;
                case "-c" or "--config" or "--enable" or "--disable" or "--listen":
                    position++;
                    break;
            }
        return true;
    }
}
