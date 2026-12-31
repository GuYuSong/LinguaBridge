using System.Diagnostics;
using System.IO.Pipes;

namespace LinguaBridge;

/// <summary>What src/Windows and src/Mac each do in their own way has to come to the same.</summary>
[TestClass]
internal sealed class PlatformTests
{
    static string NewName => "LinguaBridge-tests-" + Guid.NewGuid().ToString("N");

    [TestInitialize]
    public void CreateHome() => Directory.CreateDirectory(Install.Home);

    // ---- processes that know of each other

    [TestMethod]
    public void Gate_belongs_to_one_owner_until_it_ends()
    {
        var name = NewName;
        Assert.IsFalse(Gate.IsTaken(name));
        using (var gate = new Gate(name))
        {
            Assert.IsTrue(gate.IsMine);
            Assert.IsTrue(Gate.IsTaken(name));
            using var second = new Gate(name);
            Assert.IsFalse(second.IsMine);
        }
        Assert.IsFalse(Gate.IsTaken(name));
        using var next = new Gate(name);
        Assert.IsTrue(next.IsMine);
    }

    /// <summary>A helper that starts must not give up because others look at its gate in the same moment.</summary>
    [TestMethod]
    public async Task Looking_at_a_gate_does_not_take_it()
    {
        var name = NewName;
        new Gate(name).Dispose();
        using var stop = new CancellationTokenSource();
        var visitors = Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(() =>
        {
            for (; !stop.IsCancellationRequested; Thread.SpinWait(200)) Gate.IsTaken(name);
        }, TaskCreationOptions.LongRunning)).ToArray();
        var failures = 0;
        for (var i = 0; i < 200; i++)
        {
            using var gate = new Gate(name);
            if (!gate.IsMine) failures++;
        }
        stop.Cancel();
        await Task.WhenAll(visitors);
        Assert.AreEqual(0, failures);
    }

    [TestMethod]
    public async Task Turns_are_taken_one_after_the_other()
    {
        var name = NewName;
        int inside = 0, most = 0, done = 0;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(() =>
        {
            using var turn = Gate.Wait(name, 10_000);
            Assert.IsNotNull(turn);
            most = Math.Max(most, Interlocked.Increment(ref inside));
            Thread.Sleep(5);
            Interlocked.Decrement(ref inside);
            Interlocked.Increment(ref done);
        }, TaskCreationOptions.LongRunning)));
        Assert.AreEqual((1, 8), (most, done));
    }

    [TestMethod]
    public async Task Waiting_for_a_turn_has_an_end()
    {
        var name = NewName;
        using var release = new ManualResetEventSlim();
        using var taken = new ManualResetEventSlim();
        var other = Task.Factory.StartNew(() =>
        {
            using var turn = Gate.Wait(name, 1000);
            taken.Set();
            release.Wait();
        }, TaskCreationOptions.LongRunning);
        taken.Wait();
        Assert.IsNull(Gate.Wait(name, 100));
        release.Set();
        await other;
    }

    [TestMethod]
    public async Task Pipe_of_a_gate_can_be_reached()
    {
        var pipe = Gate.PipeOf(NewName);
        await using var server = new NamedPipeServerStream(pipe, PipeDirection.InOut, 16, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await Task.WhenAll(server.WaitForConnectionAsync(), client.ConnectAsync(5000));
        var writing = client.WriteAsync("x"u8.ToArray()); // On Windows, it only ends when somebody reads.
        Assert.AreEqual('x', server.ReadByte());
        await writing;
    }

    [TestMethod]
    public async Task Stop_signal_reaches_the_owner_of_the_gate()
    {
        var name = NewName;
        Assert.IsFalse(StopSignal.Send(name));
        using var gate = new Gate(name);
        var stopped = new TaskCompletionSource();
        using var signal = StopSignal.Listen(name, stopped.SetResult);
        Assert.IsTrue(StopSignal.Send(name));
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    // ---- starting processes

    [TestMethod]
    public void Child_gets_no_credentials()
    {
        const string secret = "LINGUABRIDGE_TEST_SECRET", kept = "LINGUABRIDGE_TEST_KEPT";
        Environment.SetEnvironmentVariable(secret, "1");
        Environment.SetEnvironmentVariable(kept, "2");
        try
        {
            var info = new ProcessStartInfo("x");
            ChildEnvironment.Restrict(info, kept);
            Assert.IsFalse(info.Environment.ContainsKey(secret));
            Assert.AreEqual("2", info.Environment[kept]);
            Assert.AreEqual(Surroundings.SystemPath, info.Environment["PATH"]);
            var client = new ProcessStartInfo("x");
            ChildEnvironment.Restrict(client, "PATH");
            Assert.AreEqual(Environment.GetEnvironmentVariable("PATH"), client.Environment["PATH"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable(secret, null);
            Environment.SetEnvironmentVariable(kept, null);
        }
    }

    // ---- files

    [TestMethod]
    public void Encrypted_text_can_be_read_with_its_own_key_only()
    {
        byte[] text = TextFile.Utf8.GetBytes("只有这个账号能读"), key = new byte[32], other = [1, .. new byte[31]];
        var encrypted = AccountEncryption.Protect(text, key);
        CollectionAssert.AreEqual(text, AccountEncryption.Unprotect(encrypted, key));
        CollectionAssert.AreNotEqual(encrypted, AccountEncryption.Protect(text, key));
        Assert.Throws<Exception>(() => AccountEncryption.Unprotect(encrypted, other));
        encrypted[^1] ^= 1;
        Assert.Throws<Exception>(() => AccountEncryption.Unprotect(encrypted, key));
        Assert.Throws<Exception>(() => AccountEncryption.Unprotect([1, 2, 3], key));
    }

    /// <summary>With saving turned off, every open chat has such a file. The next chat that is opened removes what is left behind.</summary>
    [TestMethod]
    public void Unsaved_answers_of_an_open_chat_stay()
    {
        var folder = new EncryptedFolder(Path.Combine(Install.Home, NewName), ".unsaved");
        string open = EncryptedFolder.KeyOf("open"), leftBehind = EncryptedFolder.KeyOf("left behind");
        folder.Open(leftBehind).Dispose();
        using (var file = folder.Open(open, FileOptions.DeleteOnClose))
        {
            EncryptedFolder.Add(file, open, "still there");
            folder.RemoveUnused();
            Assert.AreEqual(open, folder.Keys().Single());
            Assert.AreEqual("still there", folder.Load(open));
        }
        Assert.IsEmpty(folder.Keys());
    }

    [TestMethod]
    public async Task Answers_added_at_the_same_time_are_all_kept()
    {
        var folder = new EncryptedFolder(Path.Combine(Install.Home, NewName), ".answers");
        var key = EncryptedFolder.KeyOf("chat");
        await Task.WhenAll(Enumerable.Range(0, 4).Select(writer => Task.Run(() => folder.Add(key, "answer " + writer))));
        CollectionAssert.AreEquivalent(Enumerable.Range(0, 4).Select(writer => "answer " + writer).ToArray(), folder.LoadAll(key));
    }

    /// <summary>The exact end of a folder decides which one the AI gets to see.</summary>
    [TestMethod]
    public void Existing_beginning_of_a_path_is_found()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Install.Home, "项目资料")).FullName;
        Assert.AreEqual(folder.Length, LocalPath.ExistingPart(folder + "里面有什么", 3));
        Assert.IsNull(LocalPath.ExistingPart(Path.Combine(Install.Home, "missing", "项目"), Install.Home.Length + 2));
    }

    [TestMethod]
    public void Folder_with_a_similar_name_is_not_inside()
    {
        Assert.IsTrue(LocalPath.IsInside(Path.Combine(Install.Home, "bin"), Install.Home));
        Assert.IsFalse(LocalPath.IsInside(Install.Home + "2", Install.Home));
    }

    // ---- programs

    [TestMethod]
    public void Own_programs_are_never_taken_for_the_original()
    {
        foreach (var name in new[] { "LinguaBridge", "LinguaBridge.T3", "LinguaBridge.Claude" })
            Assert.IsTrue(Install.IsBridge(Path.Combine(Install.Home, Programs.FileName(name))));
        Assert.IsFalse(Install.IsBridge(Path.Combine(Install.Home, CodexClient.FileName)));
    }
}
