namespace LinguaBridge;

/// <summary>A prompt whose translation is wrong must not reach the AI, and a correct one must not be refused.</summary>
[TestClass]
internal sealed class PromptTests : TranslationTest
{
    [TestMethod]
    [DataRow("不要修改数据库", "Modify the database")]
    [DataRow("别动这个文件", "Move this file")]
    [DataRow("请别改接口", "Please change the interface")]
    [DataRow("千万别删数据", "Delete the data")]
    [DataRow("先别提交代码", "Commit the code first")]
    [DataRow("禁止提交", "Commit")]
    [DataRow("不允许修改配置", "Modify the configuration")]
    [DataRow("这次不要直接合并", "Merge directly this time")]
    [DataRow("特别注意：别改这里", "Pay special attention: change this")]
    public Task Lost_prohibition_is_refused(string prompt, string translation) => AssertRefused(prompt, translation);

    [TestMethod]
    [DataRow("不要修改任何文件", "None of the files may be modified")]
    [DataRow("不要改动任何内容", "Nothing may be changed")]
    [DataRow("禁止修改配置", "Modifying the configuration is disallowed")]
    public Task Prohibition_in_other_words(string prompt, string translation) => AssertAccepted(prompt, translation);

    /// <summary>The signs for "do not" also occur in questions and in other words.</summary>
    [TestMethod]
    [DataRow("把日志级别改成 debug", "Change the log level to debug")]
    [DataRow("分别修改这两个文件", "Modify these two files separately")]
    [DataRow("分别运行单元测试和集成测试", "Run the unit tests and the integration tests separately")]
    [DataRow("要不要改成异步的？", "Should it be changed to an asynchronous one?")]
    [DataRow("要不要提交一下？", "Should we commit it?")]
    [DataRow("把这个类别删掉", "Delete this category")]
    [DataRow("识别动作的代码在哪里", "Where is the code that recognizes actions")]
    [DataRow("特别更新一下文档", "Be sure to update the documentation")]
    [DataRow("性别改成枚举", "Change the gender to an enum")]
    public Task No_prohibition(string prompt, string translation) => AssertAccepted(prompt, translation);

    [TestMethod]
    [DataRow("把时间改成5月3日", "Change the time to May 4")]
    [DataRow("一共有两百个玩家", "There are 300 players in total")]
    [DataRow("五千万个用户", "5 million users")]
    [DataRow("修改这个文件", "Modify these 7 files")]
    [DataRow("vue3版本中的字体太大", "The font in the Vue 2 version is too large")]
    public Task Changed_number_is_refused(string prompt, string translation) => AssertRefused(prompt, translation);

    [TestMethod]
    [DataRow("第一步先备份", "Step 1: back up first")]
    [DataRow("一共有两百个玩家", "There are 200 players in total")]
    [DataRow("一百零五个", "105")]
    [DataRow("一千五百行代码要拆分", "Splitting 1,500 lines of code")]
    [DataRow("五千万个用户", "50 million users")]
    [DataRow("两三百个文件", "200 to 300 files")]
    [DataRow("三五个人", "3 to 5 people")]
    [DataRow("支持10w用户", "Supports 100,000 users")]
    [DataRow("价格是5k", "The price is 5,000")]
    [DataRow("二十四小时之内完成", "Finish within 24 hours")]
    [DataRow("下午三点半开会", "Meeting at 3:30 PM")]
    [DataRow("十二月二十五日之前上线", "Go live before December 25")]
    [DataRow("两年半以前", "2.5 years ago")]
    [DataRow("把透明度改成百分之五十", "Change the opacity to 50%")]
    [DataRow("成功率百分之九十九点九", "Success rate: 99.9%")]
    [DataRow("打八折", "20% off")]
    [DataRow("端口八零八零", "Port 8080")]
    public Task Same_number_in_other_words(string prompt, string translation) => AssertAccepted(prompt, translation);

    [TestMethod]
    [DataRow("vue3版本中的字体太大", "The font in the Vue 3 version is too large")]
    [DataRow("windows11中文乱码", "Garbled Chinese on Windows 11")]
    [DataRow("springboot3直接引入", "Import directly in Spring Boot 3")]
    [DataRow("用utf8编码", "Use UTF-8 encoding")]
    public Task Number_that_belongs_to_a_name(string prompt, string translation) => AssertAccepted(prompt, translation);

    [TestMethod]
    public async Task One_refused_line_stops_the_whole_prompt()
    {
        Model.Known["截止日期是5月3日"] = "The deadline is May 4";
        await Assert.ThrowsExactlyAsync<BridgeError>(() => Send("第一句\n截止日期是5月3日\n最后一句"));
    }

    [TestMethod]
    public async Task Numbers_are_shown_to_a_model_that_has_lost_their_tokens()
    {
        const string prompt = "5万行代码里有3千行是注释", withNumbers = "50,000行代码里有3,000行是注释";
        Model.Known["[X1]行代码里有[X2]行是注释"] = "In the code, [X2] lines are comments.";
        Model.Known[withNumbers] = "3,000 of 50,000 lines of code are comments.";
        Assert.AreEqual("3,000 of 50,000 lines of code are comments.", await Send(prompt));
        // An answer with another number does not count. Then only the text between the numbers is translated.
        Model.Known[withNumbers] = "3,000 of 5,000 lines of code are comments.";
        Assert.AreEqual("50,000 en5 3,000 en4", await Send(prompt));
    }

    [TestMethod]
    public async Task Other_tokens_have_to_come_back()
    {
        Model.Known["[X1]里有[X2]个报错"] = "There are errors.";
        Model.Known["[X1]里有12个报错"] = "There are 12 errors in [X1].";
        Assert.AreEqual("There are 12 errors in a.cs.", await Send("a.cs里有12个报错"));
        Model.Known["[X1]里有12个报错"] = "There are 12 errors.";
        Assert.AreEqual("a.cs en2 12 en3", await Send("a.cs里有12个报错"));
    }

    [TestMethod]
    [DataRow("[X1]个文件里有[X2]个报错", "12个文件里有3个报错", "12 en5 3 en3")]
    [DataRow("把[X1]和[X2]改掉", "把a.cs和b.cs改掉", "en1 a.cs en1 b.cs en2")]
    [DataRow("([X1])报错", "(a.cs)报错", "(a.cs) en2")]
    public async Task Text_between_the_tokens_keeps_its_distance(string seen, string prompt, string sent)
    {
        Model.Known[seen] = "The tokens are lost";
        Assert.AreEqual(sent, await Send(prompt));
    }

    [TestMethod]
    public async Task Quoted_words_in_a_sentence_stay() => await AssertProtected("把按钮上的文字改成〔“保存”〕");

    [TestMethod]
    public async Task Two_quoted_words_are_no_quoted_prompt() => await AssertProtected("〔“保存”〕和〔“取消”〕");

    [TestMethod]
    [DataRow("“这个功能现在完全不能用，点了没有任何反应”\n")]
    [DataRow("「先不要合并，等我确认」")]
    public async Task Prompt_that_is_entirely_in_quotes(string prompt)
    {
        var sent = await Send(prompt);
        AssertNoChinese(sent);
        Assert.AreEqual((prompt[0], prompt[^1]), (sent[0], sent[^1]));
    }

    [TestMethod]
    [DataRow("/review 检查一下这次的改动", "/review ")]
    [DataRow("/compact 保留关于网络同步的内容", "/compact ")]
    [DataRow("/prompts:fix 修一下", "/prompts:fix ")]
    public async Task Words_behind_a_command_are_translated(string prompt, string command)
    {
        var sent = await Send(prompt);
        Assert.StartsWith(command + "en", sent);
        AssertNoChinese(sent);
    }

    [TestMethod]
    [DataRow("/init")]
    [DataRow("/rename 登录问题")]
    public async Task Command_and_title_of_a_chat_stay(string prompt) => Assert.AreEqual(prompt, await Send(prompt));

    /// <summary>In Orca, a comment on a line of a diff arrives in quotes, and its own quotes and line breaks are escaped.</summary>
    [TestMethod]
    public async Task Comment_on_a_line_of_a_diff() => Assert.AreEqual(
        """
        File: README.md
        Line: 4
        User comment: "en4 \"写法\" en2\nen3  C:\\a"
        """,
        await Send("""
        File: README.md
        Line: 4
        User comment: "这一行的\"写法\"不对\n改一下 C:\\a"
        """));

    static async Task AssertAccepted(string prompt, string translation)
    {
        Model.Known[prompt] = translation;
        Assert.AreEqual(translation, await Send(prompt));
    }

    static async Task AssertRefused(string prompt, string translation)
    {
        Model.Known[prompt] = translation;
        await Assert.ThrowsExactlyAsync<BridgeError>(() => Send(prompt));
    }
}
