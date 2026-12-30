using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>Numbers with a scale, percentages and fractions. The program converts them, because models tend to get them wrong.</summary>
[TestClass]
internal sealed partial class AmountTests : TranslationTest
{
    [TestMethod]
    [DataRow("支持100万用户", "1,000,000")]
    [DataRow("数据库里有3.5亿条记录", "350,000,000")]
    [DataRow("一共3千万条日志", "30,000,000")]
    [DataRow("营收达到30亿", "3,000,000,000")]
    [DataRow("扫描了2万亿行", "2,000,000,000,000")]
    [DataRow("文件有6千行", "6,000")]
    [DataRow("第1百行", "100")]
    [DataRow("内存泄漏了2.5万个对象", "25,000")]
    [DataRow("大概1万2千个", "12,000")]
    [DataRow("3亿5000万人", "350,000,000")]
    [DataRow("1千2百5左右", "1,250")]
    [DataRow("一共12万3456条", "123,456")]
    [DataRow("一共10万零5百条记录", "100,500")]
    [DataRow("1万零5个文件", "10,005")]
    [DataRow("1千零24个", "1,024")]
    [DataRow("预算 150 万左右", "1,500,000")]
    [DataRow("２万个文件", "20,000")]
    [DataRow("花了￥3万块", "￥30,000")]
    [DataRow("3万千米的路程", "30,000")]
    [DataRow("2022年1亿2023年2亿", "100,000,000")]
    public Task Scale(string prompt, string amount) => AssertSent(prompt, amount);

    /// <summary>The last scale can be left out: "3万5" is 35,000.</summary>
    [TestMethod]
    [DataRow("预算3万5够不够", "35,000")]
    [DataRow("大概1万2左右", "12,000")]
    [DataRow("跑完要1万2.", "12,000")]
    [DataRow("从1万2涨到1万5", "15,000")]
    [DataRow("在1万2到1万5之间", "15,000")]
    [DataRow("花了2千5", "2,500")]
    [DataRow("3千万5的预算", "35,000,000")]
    [DataRow("1亿2的播放量", "120,000,000")]
    public Task Short_form(string prompt, string amount) => AssertSent(prompt, amount);

    [TestMethod]
    [DataRow("有3百多个警告", "300+")]
    [DataRow("有300多个警告", "300+")]
    [DataRow("用了10多年", "10+")]
    [DataRow("有20多万行", "200,000+")]
    [DataRow("有3百多万用户", "3,000,000+")]
    [DataRow("花了1千多万", "10,000,000+")]
    [DataRow("一共5千余万元", "50,000,000+")]
    [DataRow("有1200多个文件", "1,200+")]
    [DataRow("有1,200多个文件", "1,200+")]
    public Task More_than(string prompt, string amount) => AssertSent(prompt, amount);

    [TestMethod]
    [DataRow("大约3到5万人", "30,000-50,000")]
    [DataRow("10-20万行", "100,000-200,000")]
    [DataRow("3到5万2千人", "30,000-52,000")]
    [DataRow("100到300多个", "100-300+")]
    [DataRow("取值范围是1到100万", "1-1,000,000")]
    [DataRow("提升了3到5成", "30%-50%")]
    [DataRow("百分之5到10的用户", "5%-10%")]
    public Task Range(string prompt, string amount) => AssertSent(prompt, amount);

    [TestMethod]
    [DataRow("性能提升了3成", "30%")]
    [DataRow("百分之30的请求超时", "30%")]
    [DataRow("百分之99.9的可用性", "99.9%")]
    [DataRow("千分之5的概率会崩溃", "5/1,000")]
    [DataRow("误差在万分之3以内", "3/10,000")]
    [DataRow("十万分之3的概率", "3/100,000")]
    [DataRow("80万分之1的概率", "1/800,000")]
    [DataRow("3分之2的用例失败了", "2/3")]
    public Task Percentage_and_fraction(string prompt, string amount) => AssertSent(prompt, amount);

    /// <summary>The word behind the amount begins with a sign that could also belong to a scale.</summary>
    [TestMethod]
    [DataRow("预算3千万不够用", "30,000,000")]
    [DataRow("工资3万一个月", "30,000")]
    [DataRow("5万一年的费用", "50,000")]
    [DataRow("10万能不能搞定", "100,000")]
    [DataRow("大概要3百分钟", "300")]
    [DataRow("账户里有3万余额", "30,000 ")]
    [DataRow("跑完3万多久", "30,000 ")]
    [DataRow("3万事件没有处理", "30,000")]
    [DataRow("数据有2亿千万别全表扫描", "200,000,000 ")]
    [DataRow("3成员工反馈卡顿", "30%")]
    [DataRow("3成用户没有更新", "30%")]
    [DataRow("3成品牌没有图标", "30%")]
    [DataRow("3成本地文件没有同步", "30%")]
    [DataRow("提升3成效率", "30%")]
    [DataRow("少了2成交易", "20%")]
    public Task Amount_before_a_similar_word(string prompt, string amount) => AssertSent(prompt, amount);

    /// <summary>Words such as "千万" (by all means) or "成功" have nothing to do with the number in front of them.</summary>
    [TestMethod]
    [DataRow("端口8080千万别改", "8080")]
    [DataRow("步骤3千万不要跳过", "3")]
    [DataRow("方案2千万要先备份", "2")]
    [DataRow("配置5千万记得改回来", "5")]
    [DataRow("版本3万一出错怎么办", "3")]
    [DataRow("超时设成30万一不够再加", "30")]
    [DataRow("准确率提升了5百分点", "5")]
    [DataRow("方案2成熟吗", "2")]
    [DataRow("第3成绩单打不开", "3")]
    [DataRow("测试4成功了", "4")]
    [DataRow("阶段2成效不明显", "2")]
    [DataRow("订单7成交之后没有通知", "7")]
    [DataRow("相机2成像模糊", "2")]
    [DataRow("版本3多个地方报错", "3")]
    [DataRow("端口8080多个进程在用", "8080")]
    [DataRow("3千米以外的敌人", "3")]
    [DataRow("重量超过3千克", "3")]
    [DataRow("3成员的小队", "3")]
    public async Task Number_before_a_word_that_looks_like_a_scale(string prompt, string number)
    {
        var sent = await Send(prompt);
        Assert.AreEqual(number, string.Join(" ", NumberInText.Matches(sent).Select(found => found.Value)), sent);
    }

    [TestMethod]
    [DataRow("三百分之2的概率", "2%")]
    [DataRow("工资2万1个月", "21,000")]
    [DataRow("工资2万1个月", "20,0001")]
    [DataRow("每天2万1台机器", "21,000")]
    [DataRow("支持5万GetName()调用", "50,000GetName")]
    [DataRow("2百5十个", "250 ")]
    [DataRow("3万5.2版本", "35")]
    [DataRow("2千5%的折扣", "2,500")]
    [DataRow("分别是1万2万3万", "60,000")]
    [DataRow("1百500", "600")]
    [DataRow("80万分之1的概率", "800,000/1")]
    public async Task Never_a_wrong_amount(string prompt, string wrong) => Assert.DoesNotContain(wrong, await Send(prompt));

    [TestMethod]
    [DataRow("The table has 3.5 billion rows.", "35亿")]
    [DataRow("About 2 billion requests per month.", "20亿")]
    [DataRow("It has 1.2 million users.", "120万")]
    [DataRow("It holds 1,500 million rows.", "15亿")]
    [DataRow("The limit is 100 thousand entries.", "10万")]
    [DataRow("It has 5 thousand lines.", "5000")]
    [DataRow("More than 1 trillion rows were scanned.", "1万亿")]
    [DataRow("It dropped from 4 million to 250 thousand.", "25万")]
    [DataRow("We expect 3 to 5 million users.", "300万-500万")]
    [DataRow("Between 3 and 5 million rows were deleted.", "300万-500万")]
    [DataRow("Version 3 and 5 million users", "500万")]
    [DataRow("The market is worth $7.5 billion now.", "$75亿")]
    [DataRow("It costs $3 to $5 million.", "$300万-500万")]
    [DataRow("About €2-€3 billion were spent.", "€20亿-30亿")]
    public async Task Scale_in_an_answer(string answer, string amount) => Assert.Contains(amount, await Show(answer));

    /// <summary>Japanese and Korean count in steps of ten thousand too. An empty string means that this is no amount.</summary>
    [TestMethod]
    [DataRow("3만 5천원", "en", "35,000")]
    [DataRow("2억 5000만 원", "en", "250,000,000")]
    [DataRow("150만 명", "en", "1,500,000")]
    [DataRow("3만 5만", "en", "")]
    [DataRow("1万2千円", "en", "12,000")]
    [DataRow("120万人", "en", "1,200,000")]
    [DataRow("3割の利用者", "en", "30%")]
    [DataRow("3割引き", "en", "30%")]
    [DataRow("3割り当て", "en", "")]
    [DataRow("3.5 million", "ja", "350万")]
    [DataRow("2.5 billion", "ko", "25억")]
    [DataRow("40 thousand", "zh-TR", "4萬")]
    [DataRow("3.5亿", "de", "350,000,000")]
    [DataRow("3.5亿", "ja", "")]
    public void Other_languages(string text, string target, string expected)
    {
        var match = TextPatterns.Protected.Match(text);
        Assert.AreEqual(expected, match.Groups["amount"].Success ? Amount.Rewrite(match, Language.Get(target)) ?? "" : "");
    }

    [TestMethod]
    public async Task Year_before_a_holiday_is_no_amount()
    {
        await Send("2024万圣节活动");
        Assert.Contains("万圣节", Model.Seen.Single());
    }

    [TestMethod]
    public async Task Number_with_commas_stays_in_one_piece()
    {
        await Show("The queue holds at most 1,024 entries.");
        Assert.DoesNotContain(",", Model.Seen.Single());
    }

    static async Task AssertSent(string prompt, string amount)
    {
        var sent = await Send(prompt);
        Assert.Contains(amount, sent);
        AssertNoChinese(sent);
    }

    /// <summary>The model of the tests writes "en5" for five Chinese signs. These are no numbers of the text.</summary>
    [GeneratedRegex(@"(?<!en)\d[\d,.]*%?")]
    private static partial Regex NumberInText { get; }
}
