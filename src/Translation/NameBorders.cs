namespace LinguaBridge;

/// <summary>
/// Chinese has no spaces, so that only the words around it tell where the name of a file or a path in a sentence begins and ends.
/// The AI can read a Chinese word that stays with a name, but half of a name leads it to no file. In doubt, a word is therefore
/// part of the name. These lists are parts of <see cref="TextPatterns"/>.
/// </summary>
internal static class NameBorders
{
    /// <summary>A sign in the name of a file. A point is one only behind a digit: "05.需求文档.docx".</summary>
    internal const string Sign = @"(?:[\w\p{Nl}\-]|(?<=[0-9])\.(?=[0-9A-Z]|" + TextPatterns.Foreign + "))";

    /// <summary>What Windows, browsers and people add to a name: "报告(1).docx" or "期中(含答案).pdf".</summary>
    internal const string Addition = @"(?:[(（][\w\-]{1,30}[)）])?";

    /// <summary>A name, up to the word behind it.</summary>
    const string Name = "(?:" + Sign + @"|[/\\])*" + Addition + @"\.(?>[A-Za-z0-9]+\s?)";

    /// <summary>The sentence is about the name that follows, so that a verb in front of it is a part of it: "更新日志.md也要改".</summary>
    const string IsTopic = "(?=" + Name + "(?:[也都还太被]|[里中]面?(?![面的])|打不开|找不到|不见了|[没丢]了))";

    /// <summary>The sentence goes on behind the name that follows, but not with something about it such as "打不开".</summary>
    const string GoesOn = "(?=" + Name + @"(?![也都还太被是有没不打报找缺已])[\w、~～])";

    /// <summary>Verbs that a name hardly begins with.</summary>
    const string ClearVerb = "打开(?!方式)|查看|双击|点击(?![次量率事])";

    /// <summary>Verbs that many names contain, such as "启动检查题.md". "更新日志.md" is the usual name of a list of changes, and never means "日志.md".</summary>
    const string Verb = "修改|更改|更新(?!日志)|删除|删掉|编辑|检查|运行|执行|新建|创建|新增|添加|覆盖|替换|读取|阅读|整理|翻译|优化|" + ClearVerb;

    /// <summary>Verbs that names often begin with. They only count behind <see cref="BeforeVerb"/>.</summary>
    const string OtherVerb = "使用|生成|导入|导出|加载|提交|上传|下载|安装|保存|复制|拷贝|移动|重命名|合并|处理|分析|总结|解析|对比|参考|引用|保留|补充|完善|调整|重写|发送|发布|解压|压缩"
        + "|打包|转换|清空|清理|移除|关闭|启动|测试|修复|备份|恢复|还原|搜索|扫描|打印|碰|动(?![态画作物力机员词手感])"
        + "|看(?![板护法点不])|改(?![造进版善动名])|写(?![作字真入])|删(?![除减])|读(?![取书者数后])|用(?![户例途料工品法电语词于到])";

    /// <summary>What can stand between a verb and the name: "改下配置.json" and "新建一个说明.md".</summary>
    const string BehindVerb = "(?:一下|下(?![载拉单级一属线面周次个午班])|了|完(?![整成善全结]))?(?:一[个份]|[这那][个份])?";

    /// <summary>With one of these words, such a verb is rather the beginning of a name: "更新日志.md" and "修改密码.png".</summary>
    const string NounBehindVerb = @"日志|记录|说明|报告|清单|计划|指南|手册|步骤|脚本|文档|列表|方案|教程|流程|规范|须知|历史|内容|意见|建议|对照|数据|配置|结果|总结"
        + @"|密码|权限|分辨率|时序|版|表|题|页|图|后|前|或|和|与|及|的|过|\.";

    /// <summary>Words that need a verb behind them, so that "请更新说明.md" is about "说明.md".</summary>
    const string BeforeVerb = "(?<![申邀聘])请|[帮给]我们?|帮忙|麻烦你?|不[要能用必得许准会再]|[请切]勿|禁止|严禁|无需|(?<![级类性识区分特个告差鉴辨判派])别|再次?|(?<![优预事领率原祖])先"
        + "|(?<![合归兼吞])并且?|只(?!读)|只需|务必|仅|强制|重新|同步(?=更新|修改)|可以|即可|应该|必须|直接|也|(?<!成)就|(?<!自)我们?|你|记得|继续|尝试|(?<!过)去|[才还就也都][能会]|能否|忘了|为了"
        + "|(?:目录|文件夹|桌面|路径|项目)[下里中上]面?";

    /// <summary>Words between two parts of a sentence. A verb or the name can follow.</summary>
    const string Connector = "然后|接着|接下来|随后|另外|顺便|顺手|同时|最后|首先|其次|现在|[之以]后|(?<=[完好成过改修复写做建装试测动传存除开署载步])后|而且|所以|但是?";

    const string Adverb = "重新|直接|自动|手动|一起|一并|统一|批量|顺便|继续|开始|尝试|及时|立即|马上|仔细|同步|分别|相应地?|随意|擅自|自行|自己|再|也|都|先";

    /// <summary>"在", but neither the one of "在线" nor the one of "写在前面.md", a usual name for a foreword.</summary>
    const string At = "在(?!线(?![代性程段路])|前面|最后)";

    /// <summary>Words that hardly any name contains, and that stand directly in front of one.</summary>
    const string BeforeName = "[看改写读试跑]下(?![载面级])|看看|看到|一下(?!子)|点开(?!始)|(?<![为忘])了(?!解)(?:下(?![载拉单级一]))?(?:一[个份])?"
        + "|有一?[个份](?![性人])|(?<!关于)[这那][个份](?!人的|月[的份])|比如|例如"
        + "|(?<!火)把(?=" + Name + @"[\w、~～])|(?<![武大主名小麻])将(?![军来])(?=" + Name + @"[\w、~～])|(?:根据|按照|依照|参照)(?=" + Name + @"\w)"
        + "|(?<=[议以要过能也就都我你们并再后先接但经是可会需请该如始须起若只必前来时且写放记置义]|保存)" + At + "|(?<=[是以要能先再后并接我于续地用])从(?![业属句事])"
        + @"|(?<![\w\-])(?:" + At + @"(?!" + Sign + "*[下里中上内]面?(?:" + Verb + "))|从(?![业属句事])|给"
        + "|用(?![户例途料工品法电语词于]|" + Sign + "*(?:" + Verb + "))|对照(?![表组图物实])|参考(?![资文答书示图价值手模代]))" + GoesOn
        + "|(?:现在|目前|但是?|不过|因为|如果|所以)(?=" + Name + "[也都还太被是有没不要打报找缺已里中])"
        + "|(?:[写加放存填动并贴]|[复拷]制|更新|整理|同步|记录|[导输]出)到|[写填放塞]进|[写填]入(?![门口])|[名改存转换出]为|(?:[改转换变存写做]|[导输]出)成|名叫|叫做"
        + "|(?:目录|文件夹|桌面|项目|仓库)[下里上]面?的|(?:根目录|桌面)的";

    /// <summary>Words that a sentence begins with, but hardly a name. The first verb behind them is the one of the sentence.</summary>
    const string BeginOfSentence = @"(?:在|根据|按照|依照|参照|为了|由于|如果|可以|需要(?=[在把将从用给])|请(?![假柬示求])|帮我们?|麻烦你?|能不能|能否"
        + @"|然后|接着|[你我]们?(?!的)|用(?![户例途料工品法电语词于])|\G(?<!^))";

    /// <summary>
    /// The words of a sentence in front of the name of a file. Those that no name contains count wherever they stand, and the last
    /// ones decide. A verb alone only counts behind the beginning of a sentence, or if it is the beginning itself.
    /// </summary>
    internal const string BeforeFileName = "(?:"
        + Sign + "*(?:(?:" + BeforeVerb + "|(?:" + Connector + ")(?!" + IsTopic + "))(?:" + Adverb + "){0,2}(?:" + Verb + "|" + OtherVerb + ")" + BehindVerb + "(?!过)"
        + "|(?:然后|接着|接下来|随后|另外|而且)" + IsTopic + "|" + BeforeName + ")"
        + "|" + BeginOfSentence + Sign + "*?(?<!的)(?:" + Verb + ")(?![器者过版稿员项率]|时(?!间)|中(?![文国]))" + BehindVerb
        + @"|(?:(?<![\w\-])(?:[0-9]{1,2}\.)?|" + Sign + "*(?:需要|想要?|[还我你就只]要|得))(?!" + Name + "[也都还太被])(?:" + ClearVerb + "|(?:" + Verb + ")(?!" + NounBehindVerb + "))" + BehindVerb
        + @")(?![的.\-(（]|_(?![A-Za-z_]))";

    /// <summary>
    /// Words before the mere type of a file, longer ones first: "修改.env文件", "不要提交.env" and "支持.png". A name can consist of a
    /// verb too, but not of these.
    /// </summary>
    internal const string BeforeFileType = "把|将|请|帮我|给|先|再|然后|并|只|仅|都|也|还|不要|不能|不用|不|别|需要|要|可以|能不能|能|会|应该|直接|自动|批量|统一|重新|支持|使用|采用|用|处理|生成|导出|输出|导入|忽略|排除|包含|包括|读取|解析|加载"
        + "|双击|打开|查看|看看|看|检查|修改|编辑|改|写入|写|删除|删掉|删|清理|创建|新建|建|新增|添加|加上|加入|加|提交|推送|上传|下载|复制|拷贝|移动|重命名|替换|合并|拆分|压缩|解压|转换|转|保存|查找|找|搜索|搜|遍历|扫描|过滤|匹配|识别|引入|引用";

    /// <summary>What no name of a file ends with: "所有.md", "后缀是.txt" or "转成.webp".</summary>
    internal const string NoEndOfName = "(?<!火)把|的|是|(?<=[删改加写建看用传除为增交略掉动理成持含])了|或|与|及|从|在|(?<![总平饱])和|(?<![武大主名小麻])将|(?<!行)为|(?<!签)到|[转改换变存导弄做写拆出]成|有|全部|任何|其他|其它|各种|这些|那些|个|一下|按照|除了|比如|例如|(?<![与的和术户服])支持|后缀|扩展名";

    /// <summary>Words directly behind a path that hardly any name contains after English letters: "src下面的文件" and "D:\demo删掉".</summary>
    internal const string BehindPath = "里|下|中|上|内|的|这|那|和|与|及|或|是|在|有|被|把|到|跟|也|都|就|还|要|会|没|不|目录|文件|路径|仓库|分支|接口|页面|路由|请求|返回|响应|命令|地址|链接|端口"
        + "|删|清[空掉理除]|改[成为名]|重命名|移[到动走除]|复制|拷|搬|挪|换成|替换掉|设[为成]|转[成为]|作为|当[作成]|指向|加[一个上到入了]|放[到在进了]|新建|创建|建[个一立]|运行|执行|编译|提交|推[上送]|拉[取下]|跑"
        + "|看(?!板)|找|搜|打[不开包]|报[错了]|出错|占(?!比)|满了|太(?![阳空])|为什么|为何|怎|如何|吗|呢|吧|可以|能(?![力源量])|应该|需要|必须|已经|才|又|再|然后|但|所以|如果|之[后前外]|以[及外]"
        + "|用(?![户例途])|给|让|全部|整个|一直|" + TextPatterns.Foreign + "{1,4}一下|" + TextPatterns.Foreign + "{2,3}[到成为]|" + TextPatterns.Foreign + "{1,3}不[了过到上动开出成全对能会]"
        + "|の|を|に|は|が|で|と|も|へ|의|를|을|에|는|은|가|이|로|와|과|도";

    /// <summary>The same behind a name that is not English itself, where fewer words are clear enough: "D:\资料里面有什么".</summary>
    internal const string BehindForeignName = "里[面有的没]|下面|这个|那个|为什么|怎么|打不开|找不到|不存在|不见了|有没有|是不是|能不能|报错|删[掉除了]|清[空掉理]|改[成名为]|移[到动走除]|复制|拷|重命名";

    /// <summary>The same behind a sign that separates folders: "/usr/include/目录下", but not "D:\下载".</summary>
    internal const string BehindFolder = BehindForeignName + "|目录|文件夹|下(?![载单线拉级属])|中[的有]|的|和|与|及|是|有(?!限)";
}
