using System.Text.Json.Nodes;

namespace LinguaBridge;

/// <summary>Chats with Claude in Orca. Prompts can be added while an answer still arrives.</summary>
[TestClass]
internal sealed class ClaudeChatTests : TranslationTest
{
    [TestMethod]
    public async Task Question_and_answer()
    {
        await using var chat = Chat.WithClaude();
        await Ask(chat, "u1", "检查构建");
        chat.SayToOrca([Echo("u1"), .. Streamed("The build ", "works.\n"), Result("The build works.\n", "u1")]);
        await chat.ToOrca.Wait(message => IsResult(message, "The build works.\n"));
        Assert.AreEqual(FakeModel.InChinese("The build works.\n"), Shown(chat));
        Assert.AreEqual("检查构建: The build works.", await chat.End("S"));
    }

    [TestMethod]
    public async Task Prompt_that_joins_the_running_turn_loses_no_text()
    {
        await using var chat = Chat.WithClaude();
        await Ask(chat, "u1", "检查构建");
        chat.SayToOrca(Echo("u1"), BlockStart, Delta("The first part of this answer "));
        await Task.Delay(150);
        await Ask(chat, "u2", "再检查测试", "next");
        const string first = "The first part of this answer has arrived.\n", second = "Now the tests.\n";
        chat.SayToOrca([Delta("has arrived.\n"), BlockStop, Assistant(first), Echo("u2"), .. Streamed(second), Result(second, "u1", "u2")]);
        await chat.ToOrca.Wait(message => IsResult(message, second));
        Assert.AreEqual(FakeModel.InChinese(first + second), Shown(chat));
        Assert.AreEqual("检查构建++再检查测试: The first part of this answer has arrived. / Now the tests.", await chat.End("S"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Prompt_that_ends_the_running_turn_gets_its_own_answer(bool hasEcho)
    {
        await using var chat = Chat.WithClaude();
        await Ask(chat, "u1", "检查构建");
        chat.SayToOrca(BlockStart, Delta("The build seems "));
        await Task.Delay(150);
        await Ask(chat, "u2", "先看测试", "now");
        chat.SayToOrca(Result("", ["u1"], "aborted_streaming"));
        if (hasEcho) chat.SayToOrca(Echo("u2"));
        chat.SayToOrca([.. Streamed("All tests pass.\n"), Result("All tests pass.\n", "u2")]);
        await chat.ToOrca.Wait(message => IsResult(message, "All tests pass.\n"));
        Assert.AreEqual("检查构建: The build seems; 先看测试: All tests pass.", await chat.End("S"));
    }

    [TestMethod]
    public async Task Claude_goes_on_by_itself_after_a_turn()
    {
        await using var chat = Chat.WithClaude();
        await Ask(chat, "u1", "检查构建");
        chat.SayToOrca(Echo("u1"), Assistant("It runs.\n"), Result("It runs.\n", "u1"), Assistant("It has ended.\n"), Result("It has ended.\n", ""));
        await chat.ToOrca.Wait(message => IsResult(message, "It has ended.\n"));
        Assert.AreEqual("检查构建: It runs.; (nothing): It has ended.", await chat.End("S"));
    }

    [TestMethod]
    public async Task Cancelled_prompt_is_not_taken_for_the_next_one()
    {
        await using var chat = Chat.WithClaude();
        await Ask(chat, "u1", "检查构建");
        chat.SayToOrca(Echo("u1"));
        await Ask(chat, "u2", "不用了", "next");
        chat.SayToOrca(Assistant("It runs.\n"), new { type = "command_lifecycle", command_uuid = "u2", state = "cancelled", session_id = "S" }, Result("It runs.\n", "u1"));
        await chat.ToOrca.Wait(message => IsResult(message, "It runs.\n"));
        await Ask(chat, "u3", "看看日志");
        chat.SayToOrca(Echo("u3"), Assistant("Here it is.\n"), Result("Here it is.\n", "u3"));
        await chat.ToOrca.Wait(message => IsResult(message, "Here it is.\n"));
        Assert.AreEqual("检查构建: It runs.; 看看日志: Here it is.", await chat.End("S"));
    }

    [TestMethod]
    public async Task Half_of_an_emoji_does_not_end_the_chat()
    {
        await using var chat = Chat.WithClaude();
        chat.Orca.Send("""{"type":"user","uuid":"u1","message":{"role":"user","content":[{"type":"text","text":"\ud83d"}]},"parent_tool_use_id":null}""");
        await Ask(chat, "u2", "检查构建");
    }

    [TestMethod]
    public async Task Settings_file_that_is_locked_for_a_moment_does_not_end_the_chat()
    {
        await using var chat = Chat.WithClaude();
        Task asked;
        using (new FileStream(Install.Settings, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            asked = Ask(chat, "u1", "检查构建");
            await Task.Delay(300);
        }
        await asked;
    }

    /// <summary>Sends a prompt, and waits until Claude has received it in English.</summary>
    static async Task Ask(Chat chat, string id, string text, string? priority = null)
    {
        chat.Orca.Send(new { type = "user", uuid = id, message = new { role = "user", content = Text(text) }, parent_tool_use_id = (string?)null, session_id = "S", priority });
        var received = await chat.ToTool.Wait(message => message.Text("uuid") == id);
        AssertNoChinese(received.ToJsonString(Json.Wire));
    }

    static object[] Text(string text) => [new { type = "text", text }];

    /// <summary>Claude repeats a prompt at the moment it takes it up.</summary>
    static object Echo(string id) => new
    {
        type = "user", uuid = id, isReplay = true, message = new { role = "user", content = Text("x") }, parent_tool_use_id = (string?)null, session_id = "S"
    };

    static object Event(object @event) => new { type = "stream_event", session_id = "S", parent_tool_use_id = (string?)null, @event };
    static object BlockStart => Event(new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } });
    static object Delta(string text) => Event(new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text } });
    static object BlockStop => Event(new { type = "content_block_stop", index = 0 });
    static object Assistant(string text) => new { type = "assistant", session_id = "S", parent_tool_use_id = (string?)null, message = new { role = "assistant", content = Text(text) } };

    /// <summary>A message that arrives in pieces, and then as a whole.</summary>
    static object[] Streamed(params string[] pieces) => [BlockStart, .. pieces.Select(Delta), BlockStop, Assistant(string.Concat(pieces))];

    static object Result(string text, params string[] prompts) => Result(text, prompts, null);
    static object Result(string text, string[] prompts, string? reason) => new
    {
        type = "result", subtype = reason == null ? "success" : "error_during_execution", session_id = "S", result = text, terminal_reason = reason,
        user_message_uuid = prompts[0], user_message_uuids = prompts
    };

    static bool IsResult(JsonNode message, string text) => message.Text("type") == "result" && message.Text("result") == FakeModel.InChinese(text);

    static string Shown(Chat chat) => string.Concat(chat.ToOrca.Messages.Select(message => message["event"]?["delta"].Text("text")));
}
