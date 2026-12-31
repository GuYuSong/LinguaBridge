namespace LinguaBridge;

/// <summary>What is code and stays as it is, and what only looks like code.</summary>
[TestClass]
internal sealed class CodeTests : TranslationTest
{
    [TestMethod]
    [DataRow("git commit -m \"修复登录\"")]
    [DataRow("const name = \"中文名字\";")]
    [DataRow("const 中文 = 1;")]
    [DataRow("return foo(\"你好\");")]
    [DataRow("return 结果;")]
    [DataRow("log(\"完成\");")]
    [DataRow("class 怪物:")]
    [DataRow("public class 怪物管理器 {")]
    public async Task Line_of_code_in_a_prompt(string line) => Assert.AreEqual(line, await Send(line));

    [TestMethod]
    [DataRow("return value;")]
    [DataRow("foo(bar(baz(1)));")]
    [DataRow("-    int a = 1;")]
    [DataRow("+    foo();")]
    [DataRow("-  `foo ${bar}` + baz,")]
    [DataRow("-  return `a`;")]
    [DataRow("+  [1, 2, 3],")]
    [DataRow("--- a/src/x.cs")]
    [DataRow("npm run build")]
    [DataRow("brew install --cask t3-code")]
    [DataRow("git push origin main")]
    [DataRow("git commit -m \"fix the bug of this\"")]
    [DataRow("dotnet publish src/x.csproj -c Release")]
    [DataRow("curl -H \"a: the b\" https://x.y/z")]
    [DataRow("at System.Foo.Bar(String a)")]
    [DataRow("IOException: file not found")]
    public async Task Line_of_code_in_an_answer(string line) => Assert.AreEqual(line, await Show(line));

    [TestMethod]
    [DataRow("import 的时候报错:")]
    [DataRow("return 之前要先检查一下(很重要)")]
    [DataRow("return value的时候，类型不对:")]
    [DataRow("class 和 struct 有什么区别:")]
    [DataRow("using 语句放在哪里:")]
    [DataRow("using 语句的位置不对，应该放在最上面(文件开头)")]
    [DataRow("void 函数不需要返回值;")]
    [DataRow("public 方法太多了(至少20个)")]
    [DataRow("public class Profiler类下的Format方法有问题，版本4.9(最新)")]
    [DataRow("function 关键字写错了:")]
    [DataRow("npm run build之后白屏")]
    [DataRow("npm run build，然后测试")]
    [DataRow("NullReferenceException: 这个报错怎么解决")]
    [DataRow("-  删除这个功能")]
    [DataRow("+  新增一个按钮")]
    [DataRow("--- 分割线后面的内容")]
    [DataRow("$ 后面是命令")]
    public async Task Sentence_that_begins_like_code(string line) => AssertNoChinese(await Send(line));

    [TestMethod]
    [DataRow("npm stores cache data in an opaque directory of the cache.")]
    [DataRow("npm run build fails with an error.")]
    [DataRow("npm run build failed")]
    [DataRow("npm install failed.")]
    [DataRow("brew install failed.")]
    [DataRow("git stores the content of every file.")]
    [DataRow("node crashes when the port is taken.")]
    [DataRow("-  `code` with a value matching one of the above constants.")]
    [DataRow("-  **Fix** the bug first.")]
    [DataRow("-   Fix the bug first.")]
    [DataRow("-  [Guide](https://a.b/c) for the first steps")]
    public async Task Sentence_in_an_answer_that_begins_like_code(string line) => Assert.IsTrue(TextPatterns.Han.IsMatch(await Show(line)), "It stayed English.");

    [TestMethod]
    [DataRow("//注册model")]
    [DataRow("// 结果〔1〕，结果〔2〕")]
    [DataRow("/// 获取系统描述")]
    [DataRow("〔System.out.println(a.length)〕;  //结果〔1〕")]
    [DataRow("〔memcpy(a, b + 1, c)〕;  // 溢出点")]
    public Task Comments_are_translated(string marked) => AssertProtected(marked);

    [TestMethod]
    [DataRow("〔GetName()〕的返回值不对")]
    [DataRow("〔print(\"你好\")〕为什么报错")]
    [DataRow("调用〔str.replace(\"旧\", \"新\")〕之后没变化")]
    [DataRow(".〔orderByAsc(\"a\", 1)〕出现不一致")]
    [DataRow("把〔<img alt=\"图片\">〕删掉")]
    public Task Code_in_a_sentence(string marked) => AssertProtected(marked);

    /// <summary>Brackets and tags of a sentence look similar to calls, links and HTML.</summary>
    [TestMethod]
    [DataRow("T3(就是那个客户端)发出去的消息还是中文")]
    [DataRow("把Orca(新版)和〔T3(0.1.18)〕都测一遍")]
    [DataRow("Fix(修复登录失败的问题)")]
    [DataRow("Orca里面的提问(包括选项)都要翻译(很重要)")]
    [DataRow("[〔OLK-6〕.〔6〕][主线补丁回合] 解决编译报警")]
    [DataRow("登录问题 <堆栈日志：表不存在>")]
    public Task Brackets_in_a_sentence(string marked) => AssertProtected(marked);

    [TestMethod]
    public async Task Fenced_blocks_stay()
    {
        var shown = await Show("Before it.\n```js\nbuild everything now\n```\nAfter it.\n~~~\nbuild everything now\n~~~\nLast words.");
        foreach (var word in new[] { "Before", "After", "Last" }) Assert.DoesNotContain(word, shown);
        Assert.AreEqual(3, shown.Split("build everything now").Length);
    }

    [TestMethod]
    public async Task Fence_behind_a_bullet_opens_a_block()
    {
        var shown = await Show("1. ```bash\n   build everything now\n   ```\n2. Then start the program.");
        Assert.Contains("build everything now", shown);
        Assert.DoesNotContain("Then start", shown);
    }

    [TestMethod]
    public async Task Inline_code_with_three_backticks_opens_no_block() =>
        Assert.DoesNotContain("Then run", await Show("```npm install``` installs it.\nThen run the tests."));
}
