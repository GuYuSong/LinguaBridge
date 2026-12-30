using System.Collections.Concurrent;

namespace LinguaBridge;

/// <summary>Every open chat, the T3 service and the panels read the same settings file, and any of them can save it.</summary>
[TestClass]
internal sealed class SettingsTests : TranslationTest
{
    [TestMethod]
    public async Task Saving_and_reading_at_the_same_time()
    {
        using var stop = new CancellationTokenSource();
        var problems = new ConcurrentBag<string>();
        var readers = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            for (; !stop.IsCancellationRequested; await Task.Delay(1)) Try("read", () => SettingsStore.Load());
        })).ToArray();
        for (var seconds = 10; seconds < 210; seconds++, await Task.Delay(2))
            Try("save", () => SettingsStore.Replace(SettingsStore.Load(), Settings with { IdleSeconds = seconds }));
        stop.Cancel();
        await Task.WhenAll(readers);
        Assert.IsEmpty(problems, string.Join("\n", problems.Distinct()));

        void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception error) { problems.Add($"{what}: {error.Message}"); }
        }
    }

    [TestMethod]
    public async Task Saving_waits_for_a_program_that_reads_the_file()
    {
        var options = SettingsStore.Load();
        var reader = new FileStream(Install.Settings, FileMode.Open, FileAccess.Read, FileShare.Read);
        var end = Task.Run(async () => { await Task.Delay(300); reader.Dispose(); });
        SettingsStore.Replace(options, options with { IdleSeconds = 77 });
        await end;
        Assert.AreEqual(77, SettingsStore.Load().IdleSeconds);
        Assert.IsEmpty(Directory.GetFiles(Install.Home, "*.tmp"));
    }

    [TestMethod]
    public void Half_of_an_emoji_can_be_read() => Assert.AreEqual("\ufffd", Json.Parse("""{"text":"\ud83d"}""").Text("text"));
}
