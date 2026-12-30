using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Chats with Antigravity and Grok Build in Orca.</summary>
[TestClass]
internal sealed class AcpChatTests : TranslationTest
{
    [TestMethod]
    public async Task Second_prompt_before_the_first_one_is_answered()
    {
        await using var chat = Chat.WithAcp();
        await Ask(chat, 1, "检查构建");
        chat.SayToOrca(Update("agent_message_chunk", "The build is "));
        await Task.Delay(150);
        await Ask(chat, 2, "再检查测试");
        chat.SayToOrca(Update("agent_message_chunk", "fine.\n"), Answered(1), Update("agent_message_chunk", "All tests pass.\n"), Answered(2));
        await chat.ToOrca.Wait(message => HasId(message, 2));
        Assert.AreEqual(FakeModel.InChinese("The build is fine.\nAll tests pass.\n"), Shown(chat));
        Assert.AreEqual("检查构建: The build is fine.; 再检查测试: All tests pass.", await chat.End("s"));
    }

    [TestMethod]
    public async Task Second_prompt_that_is_answered_first()
    {
        await using var chat = Chat.WithAcp();
        await Ask(chat, 1, "检查构建");
        await Ask(chat, 2, "再检查测试");
        chat.SayToOrca(Answered(2), Update("agent_message_chunk", "Both are fine.\n"), Answered(1));
        await chat.ToOrca.Wait(message => HasId(message, 1));
        Assert.AreEqual(FakeModel.InChinese("Both are fine.\n"), Shown(chat));
        Assert.AreEqual("检查构建++再检查测试: Both are fine.", await chat.End("s"));
    }

    [TestMethod]
    public async Task Text_before_a_thought_is_shown_before_it()
    {
        await using var chat = Chat.WithAcp();
        await Ask(chat, 1, "检查构建");
        chat.SayToOrca(Update("agent_message_chunk", "Let me look"), Update("agent_thought_chunk", "thinking"), Update("agent_message_chunk", "Done.\n"), Answered(1));
        await chat.ToOrca.Wait(message => HasId(message, 1));
        Assert.AreEqual("agent_message_chunk agent_thought_chunk agent_message_chunk", string.Join(" ", chat.ToOrca.Messages.Select(KindOf).OfType<string>()));
    }

    static async Task Ask(Chat chat, int id, string text)
    {
        chat.Orca.Send(new { jsonrpc = "2.0", id, method = "session/prompt", @params = new { sessionId = "s", prompt = new[] { new { type = "text", text } } } });
        await chat.ToTool.Wait(message => HasId(message, id));
    }

    static object Update(string kind, string text) => new
    {
        jsonrpc = "2.0", method = "session/update", @params = new { sessionId = "s", update = new { sessionUpdate = kind, content = new { type = "text", text } } }
    };
    static object Answered(int id) => new { jsonrpc = "2.0", id, result = new { stopReason = "end_turn" } };

    static bool HasId(JsonNode message, int id) => message["id"]?.ToString() == id.ToString();
    static string? KindOf(JsonNode message) => message["params"]?["update"].Text("sessionUpdate");

    static string Shown(Chat chat) => string.Concat(chat.ToOrca.Messages.Where(message => KindOf(message) == "agent_message_chunk")
        .Select(message => message["params"]!["update"]!["content"].Text("text")));
}
