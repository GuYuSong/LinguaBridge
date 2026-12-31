namespace LinguaBridge;

/// <summary>Paths, addresses and variables in a sentence, directly followed by Chinese. None of these folders exists.</summary>
[TestClass]
internal sealed class PathTests : TranslationTest
{
    [TestMethod]
    [DataRow(@"看一下〔D:\Nowhere\demo〕里面的代码有什么问题？")]
    [DataRow(@"〔D:\Nowhere\demo〕是我的测试工程，编译一下看看")]
    [DataRow(@"〔D:\Nowhere\one〕和〔D:\Nowhere\two〕有什么区别")]
    [DataRow(@"把〔D:\Nowhere\a.cs〕复制到〔D:\Nowhere\new_folder\b.cs〕")]
    [DataRow(@"把〔D:\Nowhere\demo〕删掉")]
    [DataRow(@"把〔D:\Nowhere\demo〕清空")]
    [DataRow(@"在〔D:\Nowhere\demo〕新建一个文件夹")]
    [DataRow(@"〔D:\Nowhere\demo〕打不开")]
    [DataRow(@"去〔D:\Nowhere\demo〕看看有没有日志")]
    [DataRow(@"用〔D:\Nowhere\ffmpeg〕转一下这个视频")]
    [DataRow(@"〔C:\Nowhere\Foo〕占了〔20G〕")]
    [DataRow(@"给〔D:\Nowhere\repo〕加一个说明")]
    [DataRow(@"进〔D:\Nowhere\repo〕跑一下测试")]
    [DataRow(@"从〔D:\Nowhere\repo〕恢复昨天删除的那些资源文件")]
    [DataRow(@"把〔D:\Nowhere\repo〕提交到git")]
    [DataRow(@"把〔D:\Nowhere\repo〕备份一下")]
    [DataRow(@"〔D:\Nowhere\repo〕更新一下")]
    [DataRow(@"〔D:\Nowhere\repo〕编译不过")]
    [DataRow(@"〔D:\Nowhere\repo〕运行不了")]
    [DataRow(@"〔D:\Nowhere\repo〕怎么编译")]
    [DataRow(@"〔D:\Nowhere\repo〕太大了")]
    [DataRow(@"〔D:\Nowhere\repo〕为什么这么大")]
    [DataRow(@"〔\\192.168.1.10\share〕里面的安装包拷过来")]
    [DataRow(@"〔\\server\share〕打不开")]
    public Task Windows(string marked) => AssertProtected(marked);

    [TestMethod]
    [DataRow("把〔/var/log/app〕清空")]
    [DataRow("〔/tmp〕下面的文件都清掉")]
    [DataRow("〔/home/me/.local/share〕这个目录可以删掉吗")]
    [DataRow("把〔/home/me/文档/a.txt〕打开")]
    [DataRow("〔~/.claude/projects〕里面的记录是什么")]
    [DataRow("把〔~/.cache/foo〕删了")]
    [DataRow("把〔~/work/demo〕重新初始化")]
    [DataRow("echo xxx> 〔/proc/sys/vm/nr_hugepages〕出现内存越界访问")]
    [DataRow("日志在〔./logs/latest〕目录里")]
    [DataRow("把〔./dist〕打包")]
    [DataRow("把〔../old〕移走")]
    [DataRow("〔src/Chat/Agent.cs〕和〔src/Chat/ChatTurn.cs〕里面的注释有错别字")]
    public Task Linux_and_relative(string marked) => AssertProtected(marked);

    [TestMethod]
    [DataRow("把〔/Users/nobody/文档/a.txt〕打开")]
    [DataRow("打开〔/Users/nobody/项目/报告.docx〕看看")]
    [DataRow("〔~/Library/Logs/app〕太大了")]
    [DataRow("看看〔~/.linguabridge/t3-frontend〕下面有什么")]
    [DataRow("把〔/Applications/Nowhere.app/Contents/Info.plist〕打开")]
    [DataRow("把〔/Library/Fonts/a.ttf〕删掉")]
    [DataRow("从〔/Volumes/Data/demo〕里面拷过来")]
    [DataRow("把〔/private/tmp/nowhere/a.log〕清空")]
    public Task Mac(string marked) => AssertProtected(marked);

    [TestMethod]
    [DataRow("看看〔https://github.com/a/b/issues〕里面有没有类似的问题")]
    [DataRow("视频需要〔https://〕才可以")]
    [DataRow("可以通过设置支持〔http://〕吗")]
    [DataRow("调用〔/api/login〕接口返回〔500〕")]
    [DataRow("〔/api/users〕接口报错")]
    [DataRow("请求〔/users/list〕返回空")]
    [DataRow("接口{根地址}〔/api/callback〕错误")]
    [DataRow("调用〔/force/logout〕单点注销不生效")]
    public Task Addresses(string marked) => AssertProtected(marked);

    [TestMethod]
    [DataRow("〔$env:PATH〕里面没有这个目录")]
    [DataRow(@"把〔$env:LOCALAPPDATA\Nowhere\display〕清空")]
    [DataRow("把〔$HOME〕目录清理一下")]
    [DataRow("看看〔$HOME/.config/t3〕下面有什么")]
    [DataRow("〔%TEMP%〕目录满了")]
    [DataRow(@"日志在〔%APPDATA%\Nowhere\logs〕里面")]
    [DataRow(@"把〔%APPDATA%\Nowhere\logs〕删掉")]
    [DataRow("〔@README.md〕这个文件要更新")]
    [DataRow("〔@codex〕帮我看一下这个问题")]
    public Task Variables_and_mentions(string marked) => AssertProtected(marked);

    /// <summary>A folder that is cut would send the AI to another place.</summary>
    [TestMethod]
    [DataRow(@"打开 〔D:\Nowhere\UE5资源〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\Orca插件〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\test报告〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\house建模〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\app设置〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\pdf转换〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\db备份〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\v2用例〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\logs\下载〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\中文文档〕 这个文件夹")]
    [DataRow(@"打开 〔D:\Nowhere\项目里程碑〕 这个文件夹")]
    [DataRow(@"打开 〔%USERPROFILE%\Nowhere\T3翻译〕 这个文件夹")]
    [DataRow(@"〔D:\Nowhere\test报告〕里有错误")]
    [DataRow(@"〔D:\Nowhere\项目资料〕里面有什么")]
    [DataRow(@"把〔D:\Nowhere\项目资料〕删掉")]
    [DataRow(@"〔D:\Nowhere\资源目录〕打不开")]
    [DataRow(@"把〔E:\项目\资源\角色.uasset〕删掉")]
    [DataRow(@"〔D:\UE5的资源\角色\a.uasset〕要更新")]
    public Task Folders_with_a_Chinese_name(string marked) => AssertProtected(marked);

    /// <summary>The sign that separates folders can be the last one of a path.</summary>
    [TestMethod]
    [DataRow("头文件在对应的〔/usr/include/x86/〕目录下")]
    [DataRow(@"〔D:\Nowhere\logs\〕下面有很多文件")]
    [DataRow(@"〔D:\Nowhere\logs\〕目录太大了")]
    [DataRow("把〔./dist/〕的内容复制过去")]
    public Task Separator_at_the_end(string marked) => AssertProtected(marked);

    [TestMethod]
    [DataRow("播放〔http://a.b/c.mp4〕,失败了")]
    [DataRow(@"看〔D:\Nowhere\a.cs〕: 这里不对")]
    [DataRow("打开〔https://a.b/c?d=1&e=2〕。")]
    [DataRow("改一下〔src/a.cs:12〕这一行")]
    [DataRow("〔src/a.cs:12:5〕报错")]
    [DataRow("时间是〔12〕:〔30〕")]
    public Task Punctuation_behind_a_path(string marked) => AssertProtected(marked);

    /// <summary>With a single "/", the model may see it. It can also mean "or".</summary>
    [TestMethod]
    [DataRow("把/tmp清空", "/tmp")]
    [DataRow("访问/admin页面会跳转", "/admin")]
    [DataRow("先用/compact压缩一下", "/compact")]
    [DataRow("客户端/server端都要改", "/server")]
    [DataRow("客户端/服务器两边都要改", "/")]
    [DataRow("中/英文切换的时候卡了一下", "/")]
    public async Task Single_slash(string prompt, string part)
    {
        var sent = await Send(prompt);
        Assert.Contains(part, sent);
        AssertNoChinese(sent);
    }
}
