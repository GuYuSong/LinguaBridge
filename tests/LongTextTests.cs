using System.Text;

namespace LinguaBridge;

/// <summary>
/// Texts that could make a pattern look for its end again and again. It gives up after two seconds, and the prompt would be refused.
/// </summary>
[TestClass]
internal sealed class LongTextTests : TranslationTest
{
    const int Length = 6000;

    [TestMethod]
    [DataRow("", "把在从了请看看打开修改更新删除", "")]
    [DataRow("", "把在从了请看看打开修改更新删除", ".md")]
    [DataRow("", "然后在把根据", ".md也要改")]
    [DataRow("", "请先再不要", ".md")]
    [DataRow("", "然后更新报告(1).md和", "")]
    [DataRow("", "报告(1)", "")]
    [DataRow("", "1万2千3百", "")]
    [DataRow("src/", "目录/", "")]
    [DataRow(@"C:\", @"目录\", "")]
    [DataRow("看", "1.", "说明.md")]
    [DataRow("看", "1,234", "")]
    [DataRow("看", "a.", "")]
    [DataRow("看", "-", "")]
    [DataRow("看", "*a", "")]
    [DataRow("看", "\"'", "")]
    [DataRow("看", "(", "")]
    [DataRow("看", "[(", "")]
    [DataRow("看", "[a](", "")]
    [DataRow("看", "${{{", "")]
    [DataRow("看foo(", "a,'b',\"c\",", "")]
    public async Task Repetition(string start, string piece, string end)
    {
        // The model of the tests does not always give a plausible answer to this. Only the patterns matter here.
        try { await Send(new StringBuilder(start).Insert(start.Length, piece, Length / piece.Length).Append(end).ToString()); }
        catch (BridgeError) { }
    }
}
