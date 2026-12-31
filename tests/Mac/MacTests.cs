using System.Diagnostics;

namespace LinguaBridge;

/// <summary>What only src/Mac has to deal with. These tests also run on Linux, apart from the tools that belong to macOS.</summary>
[TestClass]
internal sealed class MacTests
{
    const UnixFileMode Executable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    string folder = "";

    [TestInitialize]
    public void CreateFolder()
    {
        folder = Programs.RealPath(Directory.CreateTempSubdirectory("LinguaBridge-tests-").FullName);
        Directory.CreateDirectory(Install.Home);
    }

    [TestCleanup]
    public void DeleteFolder() => Directory.Delete(folder, recursive: true);

    string Script(string name, string text)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "#!/bin/sh\n" + text);
        File.SetUnixFileMode(path, Executable);
        return path;
    }

    static async Task<string> Written(string file)
    {
        for (var end = DateTime.UtcNow.AddSeconds(10); DateTime.UtcNow < end; await Task.Delay(20))
            if (File.Exists(file) && await File.ReadAllTextAsync(file) is { Length: > 0 } text && text.EndsWith('\n')) return text.TrimEnd();
        throw new AssertFailedException("Nothing was written to " + file);
    }

    /// <summary>A process that has ended can stay in the list as "Z" until somebody takes note of it.</summary>
    static bool IsRunning(int id) => SystemTool.Run("/bin/ps", ["-o", "stat=", "-p", id.ToString()]).Output.Trim() is { Length: > 0 } state && state[0] != 'Z';

    static async Task AssertEnds(int id)
    {
        for (var end = DateTime.UtcNow.AddSeconds(8); IsRunning(id); await Task.Delay(50))
            if (DateTime.UtcNow > end) throw new AssertFailedException($"Process {id} is still running.");
    }

    // ---- gates

    /// <summary>The lock of a process that has crashed is gone, but its file is still there.</summary>
    [TestMethod]
    public void Gate_can_be_taken_after_a_crash_and_leaves_no_file()
    {
        var name = "LinguaBridge-tests-" + Guid.NewGuid().ToString("N");
        var file = Path.Combine(Install.Home, "run", name);
        new Gate(name).Dispose();
        Assert.IsFalse(File.Exists(file));
        File.WriteAllText(file, "");
        Assert.IsFalse(Gate.IsTaken(name));
        using (var gate = new Gate(name)) Assert.IsTrue(gate.IsMine);
        Assert.IsFalse(File.Exists(file));
        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(file)!));
    }

    [TestMethod]
    public void Real_path_of_a_folder_that_does_not_exist_yet()
    {
        var link = Path.Combine(folder, "link");
        Directory.CreateSymbolicLink(link, Directory.CreateDirectory(Path.Combine(folder, "真实")).FullName);
        Assert.AreEqual(Path.Combine(folder, "真实", "new", "home"), Programs.RealPath(Path.Combine(link, "new", "home")));
        Assert.AreEqual("/", Programs.RealPath("/"));
    }

    // ---- programs

    /// <summary>The usual path of a temporary folder on a Mac is already 49 characters long, and a socket may have 103.</summary>
    [TestMethod]
    public void Path_of_a_pipe_is_short_enough_for_a_socket()
    {
        var pipe = Gate.PipeOf("LinguaBridge-v2-" + new string('A', 32));
        Assert.IsTrue(Path.IsPathRooted(pipe));
        Assert.IsLessThanOrEqualTo(103, TextFile.Utf8.GetByteCount(pipe));
    }

    [TestMethod]
    public void Program_must_be_executable()
    {
        var program = Script("claude", "");
        Assert.IsTrue(Programs.Exists(program));
        File.SetUnixFileMode(program, UnixFileMode.UserRead);
        Assert.IsFalse(Programs.Exists(program));
        Assert.IsFalse(Programs.Exists(folder));
        Assert.IsFalse(Programs.Exists(program + "-missing"));
    }

    /// <summary>The program would otherwise start itself for ever.</summary>
    [TestMethod]
    public void Link_to_our_own_program_is_not_the_original()
    {
        var link = Path.Combine(folder, "codex");
        File.CreateSymbolicLink(link, Script("LinguaBridge", ""));
        Assert.IsTrue(Install.IsBridge(link));
        Assert.IsNull(CodexClient.TryFind(link));
        var native = Path.Combine(folder, "other", "codex");
        Directory.CreateDirectory(Path.GetDirectoryName(native)!);
        File.CreateSymbolicLink(native, Script("codex-aarch64-apple-darwin", ""));
        Assert.AreEqual(native, CodexClient.TryFind(native));
    }

    [TestMethod]
    public void Client_of_Grok_Build_is_started_by_its_own_script()
    {
        var program = Script("cursor-agent", "");
        Assert.AreEqual(new ProviderRoute(ClientKind.Cursor, program), CursorClient.Find([folder]));
    }

    // ---- processes

    /// <summary>T3 and Orca end everything in the session of a tool, even after "--version".</summary>
    [TestMethod]
    public async Task Detached_process_has_a_session_of_its_own_and_none_of_our_files()
    {
        var file = Path.Combine(folder, "result");
        var program = Script("helper", $"echo \"$1 $2 $KEPT $(ps -o sess= -p $$ | tr -d ' ') $$ $(pwd) $(ls /dev/fd | wc -l | tr -d ' ')\" > '{file}'\nexit 3\n");
        var info = new ProcessStartInfo(program) { Arguments = "bridge engine" };
        ChildEnvironment.Restrict(info);
        info.Environment["KEPT"] = "kept";
        using var process = DetachedProcess.Start(info);
        var result = (await Written(file)).Split(' ');
        Assert.AreEqual("bridge engine kept", string.Join(' ', result[..3]));
        if (OperatingSystem.IsLinux()) Assert.AreEqual(result[4], result[3], "It is not the leader of its session."); // macOS shows an address here.
        Assert.AreEqual(Install.Home, result[5]);
        Assert.IsLessThanOrEqualTo(5, int.Parse(result[6]), "It has inherited open files.");
        for (var end = DateTime.UtcNow.AddSeconds(5); !process.HasExited; await Task.Delay(20)) Assert.IsLessThan(end, DateTime.UtcNow);
    }

    [TestMethod]
    public void Program_that_is_missing_cannot_be_detached() =>
        Assert.ThrowsExactly<BridgeError>(() => DetachedProcess.Start(new ProcessStartInfo(Path.Combine(folder, "missing")) { Arguments = "x" }));

    [TestMethod]
    public async Task Child_that_was_taken_care_of_is_left_alone()
    {
        using var child = Process.Start(Script("child", "exec sleep 30\n"));
        var job = ProcessJob.Attach(child);
        job!.Dispose();
        await Task.Delay(400);
        Assert.IsTrue(IsRunning(child.Id));
        ProcessJob.End(child);
        await AssertEnds(child.Id);
    }

    [TestMethod]
    public async Task End_takes_the_children_of_a_child_with_it()
    {
        var file = Path.Combine(folder, "grandchild");
        using var child = Process.Start(Script("child", $"sleep 30 &\necho $! > '{file}'\nwait\n"));
        var grandchild = int.Parse(await Written(file));
        ProcessJob.End(child);
        await AssertEnds(child.Id);
        await AssertEnds(grandchild);
    }

    // ---- T3

    [TestMethod]
    [DataRow("T3 Code (Beta).app")]
    [DataRow("T3 Code (Beta).app/Contents/MacOS/T3 Code (Beta)")]
    public void Version_and_archive_of_T3(string path)
    {
        var contents = Directory.CreateDirectory(Path.Combine(folder, "T3 Code (Beta).app", "Contents")).FullName;
        File.WriteAllText(Path.Combine(contents, "Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0"><dict>
                <key>CFBundleName</key>
                <string>T3 Code (Beta)</string>
                <key>CFBundleShortVersionString</key>
                <string>0.1.18</string>
            </dict></plist>
            """);
        Environment.SetEnvironmentVariable("T3CODE_DESKTOP_EXE", Path.Combine(folder, path));
        try
        {
            Assert.AreEqual("0.1.18", T3App.Version);
            Assert.AreEqual(Path.Combine(contents, "Resources", "app.asar"), T3App.Archive);
            Environment.SetEnvironmentVariable("T3CODE_DESKTOP_EXE", Path.Combine(folder, "Other.app"));
            Assert.AreEqual("未安装", T3App.Version);
            Environment.SetEnvironmentVariable("T3CODE_DESKTOP_EXE", Path.Combine(folder, "T3 Code"));
            Assert.ThrowsExactly<BridgeError>(() => T3App.Version);
        }
        finally { Environment.SetEnvironmentVariable("T3CODE_DESKTOP_EXE", null); }
    }

    /// <summary>T3's settings can contain keys, so they must not become readable for others.</summary>
    [TestMethod]
    public void Settings_of_T3_stay_private()
    {
        Script("codex", "");
        var launcher = Install.InBin(Install.T3Command);
        Directory.CreateDirectory(Path.GetDirectoryName(launcher)!);
        File.WriteAllText(launcher, "");
        var settings = T3Settings.FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllText(settings, """{"providerInstances":{"codex":{"driver":"codex","config":{"binaryPath":"FOLDER/codex"}}}}""".Replace("FOLDER", folder));
        File.SetUnixFileMode(settings, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        try
        {
            Assert.IsTrue(T3Startup.Connect().AutoStart);
            Assert.Contains(launcher, File.ReadAllText(settings));
            Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(settings));
            Assert.AreEqual(Path.Combine(folder, "codex"), T3Startup.NativeCodex(launcher));
            Assert.IsFalse(T3Startup.Disconnect().Connected);
            Assert.Contains($"{folder}/codex", File.ReadAllText(settings));
        }
        finally
        {
            File.Delete(settings);
            File.Delete(Path.Combine(Install.Home, "t3-start.json"));
        }
    }

    // ---- variables

    [TestMethod]
    public void Variable_from_the_profile_of_the_shell()
    {
        var shell = Script("shell", "echo Welcome\nexport LINGUABRIDGE_FROM_PROFILE=secret\n[ \"$1\" = -ilc ] && eval \"$2\"\n");
        var (previous, own) = (Environment.GetEnvironmentVariable("SHELL"), "LINGUABRIDGE_OWN");
        Environment.SetEnvironmentVariable("SHELL", shell);
        Environment.SetEnvironmentVariable(own, "own");
        try
        {
            Assert.AreEqual("own", Surroundings.Variable(own));
            Assert.IsNull(Surroundings.Variable("LINGUABRIDGE_MISSING"));
            Assert.IsNull(Surroundings.Variable("X; touch /tmp/never"));
            // In a terminal, the profile has been read already.
            if (Surroundings.Variable("LINGUABRIDGE_FROM_PROFILE") is { } value) Assert.AreEqual("secret", value);
        }
        finally
        {
            Environment.SetEnvironmentVariable("SHELL", previous);
            Environment.SetEnvironmentVariable(own, null);
        }
    }
}
