using System.Diagnostics;
using System.Text.Json;

namespace LinguaBridge;

/// <summary>
/// The program itself, started like T3 and Orca start it, with scripts in place of the tools behind it. LINGUABRIDGE_TEST_PROGRAM
/// has to name a build of it. It never sees the real home folder.
/// </summary>
[TestClass]
internal sealed class ProgramTests : TranslationTest
{
    static readonly string? Build = Environment.GetEnvironmentVariable("LINGUABRIDGE_TEST_PROGRAM");

    string folder = "";
    string Home => Path.Combine(folder, "home");

    [TestInitialize]
    public void Install()
    {
        if (Build == null) Assert.Inconclusive("LINGUABRIDGE_TEST_PROGRAM is not set.");
        folder = Programs.RealPath(Directory.CreateTempSubdirectory("LinguaBridge-tests-").FullName);
        foreach (var name in new[] { "LinguaBridge", "LinguaBridge.Claude" })
        {
            Directory.CreateDirectory(Path.Combine(Home, "bin"));
            File.Copy(Build, Path.Combine(Home, "bin", name));
        }
        TextFile.Save(Path.Combine(Home, "settings.json"), JsonSerializer.Serialize(Settings, Json.Editable));
    }

    [TestCleanup]
    public void Delete() { if (folder != "") Directory.Delete(folder, recursive: true); }

    void Tool(string name, string script)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "#!/bin/sh\n" + script);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    Process Start(string name, params string[] arguments)
    {
        var info = new ProcessStartInfo(Path.Combine(Home, "bin", name), arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["LINGUABRIDGE_HOME"] = Home;
        info.Environment["PATH"] = folder + ":/usr/bin:/bin";
        return Process.Start(info)!;
    }

    static async Task<(int Code, string Output)> End(Process process, string input = "")
    {
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        var output = await process.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        return (process.ExitCode, output.TrimEnd('\n'));
    }

    static void Signal(string signal, int id) => SystemTool.Run("/bin/kill", ["-" + signal, id.ToString()]);

    static bool IsRunning(int id) => SystemTool.Run("/bin/ps", ["-o", "stat=", "-p", id.ToString()]).Output.Trim() is { Length: > 0 } state && state[0] != 'Z';

    // ---- commands that are no chat

    [TestMethod]
    public async Task Tool_takes_the_place_of_the_launcher()
    {
        Tool("codex", "echo $$\nprintf '<%s>' \"$@\"\necho\ncat\nexit 42\n");
        using var process = Start("LinguaBridge", "login", "two words", "\"quoted\"", "中文", "");
        var id = process.Id;
        Assert.AreEqual((42, $"{id}\n<login><two words><\"quoted\"><中文><>\nin\nput"), await End(process, "in\nput"));
    }

    [TestMethod]
    public async Task Tool_gets_the_signals()
    {
        Tool("codex", "trap 'echo stopped; exit 7' TERM\necho ready\nwhile :; do sleep 0.05; done\n");
        using var process = Start("LinguaBridge", "login");
        Assert.AreEqual("ready", await process.StandardOutput.ReadLineAsync());
        Signal("TERM", process.Id);
        Assert.AreEqual((7, "stopped"), await End(process));
    }

    /// <summary>.NET ignores the signal for a broken pipe. A tool that inherits this can go on for ever behind "| head".</summary>
    [TestMethod]
    public async Task Broken_pipe_ends_the_tool()
    {
        Tool("codex", "kill -PIPE $$\necho ignored\n");
        using var process = Start("LinguaBridge", "login");
        Assert.AreEqual("", (await End(process)).Output);
    }

    [TestMethod]
    public async Task No_file_of_this_program_is_left_behind()
    {
        Tool("codex", "");
        using var process = Start("LinguaBridge", "--version");
        var id = process.Id;
        await End(process);
        Assert.IsEmpty(Directory.GetFiles(Path.GetTempPath(), $"*-{id}-*"));
    }

    // ---- chats

    const string Question = """{"type":"user","uuid":"u","message":{"role":"user","content":[{"type":"text","text":"检查构建"}]},"parent_tool_use_id":null,"session_id":"S"}""";

    Process Chat() => Start("LinguaBridge.Claude", "-p", "--input-format", "stream-json", "--output-format", "stream-json");

    [TestMethod]
    public async Task Chat_is_translated_in_both_directions()
    {
        Tool("claude", $$"""
            read -r line; printf '%s\n' "$line" > '{{folder}}/received'
            echo '{"type":"result","subtype":"success","session_id":"S","result":"It works.","user_message_uuids":["u"]}'
            """ + "\n");
        using var process = Chat();
        await process.StandardInput.WriteLineAsync(Question);
        var answer = Json.Parse((await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)))!);
        Assert.AreEqual(FakeModel.InChinese("It works."), answer.Text("result"));
        AssertNoChinese(File.ReadAllText(Path.Combine(folder, "received")));
        Assert.AreEqual(0, (await End(process)).Code);
    }

    /// <summary>Orca keeps its end of the pipe open until it hears that the tool has ended.</summary>
    [TestMethod]
    public async Task Launcher_ends_together_with_the_tool()
    {
        Tool("claude", "echo '{\"type\":\"system\"}'\nexit 5\n");
        using var process = Chat();
        Assert.AreEqual("""{"type":"system"}""", await process.StandardOutput.ReadLineAsync());
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.AreEqual(5, process.ExitCode);
    }

    /// <summary>The AI must not go on working in a chat that Orca has closed by force.</summary>
    [TestMethod]
    [DataRow("KILL")]
    [DataRow("TERM")]
    public async Task Tool_ends_together_with_the_launcher(string signal)
    {
        Tool("claude", $"echo $$ > '{folder}/id'\ntrap '' HUP\nwhile :; do sleep 0.05; done\n");
        using var process = Chat();
        var file = Path.Combine(folder, "id");
        for (var end = DateTime.UtcNow.AddSeconds(20); !File.Exists(file) || File.ReadAllText(file) == ""; await Task.Delay(20)) Assert.IsLessThan(end, DateTime.UtcNow);
        var tool = int.Parse(File.ReadAllText(file));
        Signal(signal, process.Id);
        for (var end = DateTime.UtcNow.AddSeconds(10); IsRunning(tool); await Task.Delay(50)) Assert.IsLessThan(end, DateTime.UtcNow, "The tool is still running.");
    }
}
