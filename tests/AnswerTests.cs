namespace LinguaBridge;

/// <summary>Answers of the AI, as a whole and while they arrive.</summary>
[TestClass]
internal sealed class AnswerTests : TranslationTest
{
    [TestMethod]
    public async Task One_refused_sentence_does_not_stop_the_others()
    {
        Model.Known["The deadline is May 3."] = "截止日期是5月4日。";
        var shown = await Show("First sentence here.\nThe deadline is May 3.\nLast sentence here.");
        Assert.Contains("The deadline is May 3.", shown);
        Assert.DoesNotContain("First", shown);
        Assert.DoesNotContain("Last", shown);
    }

    [TestMethod]
    [DataRow("Two files were changed", "修改了2个文件")]
    [DataRow("All three tests pass now", "3个测试现在都通过了")]
    [DataRow("The first step is the backup", "第1步是备份")]
    public async Task Same_number_in_other_words(string answer, string translation)
    {
        Model.Known[answer] = translation;
        Assert.AreEqual(translation, await Show(answer));
    }

    [TestMethod]
    public async Task Text_of_links_is_translated_but_not_their_target()
    {
        var shown = await Show("Read the [guide][1] and the [notes][release-notes] first.");
        Assert.Contains("][1]", shown);
        Assert.Contains("][release-notes]", shown);
        Assert.DoesNotContain("[guide]", shown);
        Assert.DoesNotContain("[notes]", shown);
    }

    /// <summary>".Then" is no name that begins with a point.</summary>
    [TestMethod]
    public async Task Sentence_that_ends_without_a_space()
    {
        await Show("It works now.Then restart it...and wait.");
        Assert.DoesNotContain("[X2]", string.Concat(Model.Seen));
    }

    [TestMethod]
    [DataRow("| Performance | The server does not run any animation updates at all. Clients are responsible for the poses and variables | Medium |\n", 12)]
    [DataRow("[note] The build has failed.\nPlease look at the log.\n", 9)]
    [DataRow("{\n  \"name\": \"some words here\",\n  \"items\": [1, 2, true]\n}\n", 7)]
    [DataRow("[\n  \"some words here\",\n  \"and more of them\"\n]\n", 5)]
    public async Task Arrives_in_pieces_and_looks_like_the_whole(string answer, int size)
    {
        var stream = new ReplyStream(Translator);
        foreach (var piece in answer.Chunk(size)) await stream.Add(new string(piece), _ => Task.CompletedTask, default);
        Assert.AreEqual(await Show(answer), await stream.Finish(default));
    }

    [TestMethod]
    [DataRow("{\n  \"name\": \"some words here\",\n  \"items\": [1, 2, true]\n}\n")]
    [DataRow("[\n  \"some words here\",\n  \"and more of them\"\n]\n")]
    public async Task Json_stays(string answer) => Assert.AreEqual(answer, await Show(answer));

    [TestMethod]
    public async Task Paragraph_that_begins_with_a_link_does_not_hold_back_the_rest()
    {
        var shown = 0;
        var stream = new ReplyStream(Translator);
        foreach (var line in new[] { "First paragraph.\n", "[README](README.md) explains it.\n", "Second paragraph.\n", "Third paragraph.\n" })
            await stream.Add(line, _ => { shown++; return Task.CompletedTask; }, default);
        Assert.AreEqual(4, shown);
    }
}
