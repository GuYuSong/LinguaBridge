namespace LinguaBridge;

/// <summary>
/// Chinese has no spaces, so that only the words around it tell where the name of a file or a path in a sentence begins and ends.
/// These lists are parts of <see cref="TextPatterns"/>.
/// </summary>
internal static class NameBorders
{
    /// <summary>Chinese words in front of a file name, which no space separates from it. Many names begin with a verb: "更新日志.md".</summary>
    internal const string BeforeFileName = "把|将(?!军|来)|帮我|请(?!假|求|柬)|双击|点击|点开|打开(?!方式)|看一下|看下|看看|查看|在(?!线)|从|了(?!解)|[写加放存改制动并新移]到|名为"
        + "|(?:修改|更新|删除|删掉|编辑|检查|运行|执行|新建|创建|新增|添加|覆盖|替换|读取|阅读|整理|翻译|优化)"
        + @"(?!日志|记录|说明|报告|清单|计划|指南|手册|步骤|脚本|文档|列表|方案|教程|流程|规范|须知|历史|内容|意见|建议|对照|数据|配置|结果|总结|版|表|后|前|或|和|与|及|\.)";

    /// <summary>
    /// Words before the mere type of a file, longer ones first: "修改.env文件", "不要提交.env" and "支持.png". A name can consist of a
    /// verb too, but not of these.
    /// </summary>
    internal const string BeforeFileType = "把|将|请|帮我|给|先|再|然后|并|只|仅|都|也|还|不要|不能|不用|不|别|需要|要|可以|能不能|能|会|应该|直接|自动|批量|统一|重新|支持|使用|采用|用|处理|生成|导出|输出|导入|忽略|排除|包含|包括|读取|解析|加载"
        + "|双击|打开|查看|看看|看|检查|修改|编辑|改|写入|写|删除|删掉|删|清理|创建|新建|建|新增|添加|加上|加入|加|提交|推送|上传|下载|复制|拷贝|移动|重命名|替换|合并|拆分|压缩|解压|转换|转|保存|查找|找|搜索|搜|遍历|扫描|过滤|匹配|识别|引入|引用";

    /// <summary>What no name of a file ends with: "所有.md", "后缀是.txt" or "转成.webp".</summary>
    internal const string NoEndOfName = "把|的|是|了|或|与|及|从|在|(?<![总平饱])和|(?<![武大主名小])将|(?<!行)为|(?<!签)到|[转改换变存导弄做写拆出]成|[所没只还含]有|全部|任何|其他|其它|各种|这些|那些|个|一下|按照|除了|比如|例如|支持|后缀|扩展名";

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
