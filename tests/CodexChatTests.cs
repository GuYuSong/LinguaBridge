namespace LinguaBridge;

/// <summary>Chats with Codex in Orca.</summary>
[TestClass]
internal sealed class CodexChatTests : TranslationTest
{
    [TestMethod]
    public async Task Question_and_answer()
    {
        await using var chat = Chat.WithCodex();
        await Ask(chat, "检查构建");
        chat.SayToOrca(Delta("It works.\n"), Completed("It works.\n"), TurnCompleted);
        var shown = await chat.ToOrca.Wait(message => message.Text("method") == "item/completed");
        Assert.AreEqual(FakeModel.InChinese("It works.\n"), shown["params"]!["item"].Text("text"));
        await chat.ToOrca.Wait(message => message.Text("method") == "turn/completed");
        Assert.AreEqual("检查构建: It works.", await chat.End("t"));
    }

    [TestMethod]
    public async Task Progress_messages_are_turned_off_while_one_arrives()
    {
        await using var chat = Chat.WithCodex();
        await Ask(chat, "检查构建");
        chat.SayToOrca(Delta("I am looking "));
        await Task.Delay(200);
        SettingsStore.Save(Settings with { TranslateProgress = false });
        chat.FollowSettings();
        chat.SayToOrca(Completed("I am looking at it.", phase: "commentary"), TurnCompleted);
        await chat.ToOrca.Wait(message => message.Text("method") == "turn/completed");
        var methods = chat.ToOrca.Messages.ConvertAll(message => message.Text("method"));
        Assert.IsLessThan(methods.IndexOf("item/completed"), methods.LastIndexOf("item/agentMessage/delta"), "Text arrived after its message was complete.");
    }

    static async Task Ask(Chat chat, string text)
    {
        chat.Orca.Send(new { id = 1, method = "turn/start", @params = new { threadId = "t", input = new[] { new { type = "text", text } } } });
        await chat.ToTool.Wait(message => message.Text("method") == "turn/start");
        chat.SayToOrca(new { id = 1, result = new { turn = new { id = "T1" } } });
    }

    static object Delta(string text) => new { method = "item/agentMessage/delta", @params = new { threadId = "t", turnId = "T1", itemId = "i", delta = text } };
    static object Completed(string text, string? phase = null) => new
    {
        method = "item/completed", @params = new { threadId = "t", turnId = "T1", item = new { type = "agentMessage", id = "i", text, phase } }
    };
    static object TurnCompleted => new { method = "turn/completed", @params = new { threadId = "t", turn = new { id = "T1", status = "completed" } } };
}
