using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>What counts as code, which parts of a line stay as they are, and what a plausible translation looks like.</summary>
internal static partial class TextPatterns
{
    const RegexOptions Plain = RegexOptions.CultureInvariant, IgnoreCase = Plain | RegexOptions.IgnoreCase;

    /// <summary>In milliseconds. A safety net against runaway matching, long enough for a computer that is busy compiling.</summary>
    internal const int Timeout = 2000;

    const string MonthName = "(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|June?|July?|Aug(?:ust)?|Sep(?:t(?:ember)?)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)";

    /// <summary>Any letter but the English ones. Directly behind something that looks like code, it belongs to the user's sentence.</summary>
    internal const string Foreign = @"[\p{L}-[a-zA-Z]]";

    /// <summary>A piece of what stands in the brackets of a call. Words of another language only count as code in quotes.</summary>
    const string Argument = @"""[^""\r\n]*""|'[^'\r\n]*'|[^()""'\r\n-[\p{L}-[a-zA-Z]]]";

    /// <summary>The ends of file names. They tell where a name is that does not consist of English letters.</summary>
    const string FileType = "(?i:md|txt|log|csv|jsonc?|xml|ya?ml|toml|ini|cfg|conf|env|lock|cmd|bat|ps1|sh|command|exe|dll|msi|lnk|reg|app|dmg|pkg|plist|dylib|zip|rar|7z|gz|apk|docx?|xlsx?|pptx?|pdf|psd|fbx"
        + "|png|jpe?g|gif|svg|webp|ico|mp[34]|wav|html?|s?css|vue|m?[jt]sx?|cs|csproj|slnx?|c|cc|cpp|hp?p?|py|java|kt|go|rs|rb|php|lua|swift|sql|proto|uasset|umap|uproject|uplugin|us[fh]|gguf)";

    // ---- lines

    [GeneratedRegex(@"[^\r\n]+|\r\n|\n|\r", Plain, Timeout)]
    internal static partial Regex Line { get; }

    /// <summary>
    /// The beginning or end of a code block. It can also begin behind the bullet of a list. With more such signs in the same line,
    /// it is only a piece of code in a sentence.
    /// </summary>
    [GeneratedRegex(@"^\s*(?:>\s*)*(?<bullet>(?:[-*+]|[0-9]{1,9}[.)])\s+)*(?<signs>\x60{3,}(?!.*\x60)|~{3,})", Plain, Timeout)]
    internal static partial Regex Fence { get; }

    /// <summary>Quote marks, headings, list bullets and check boxes in front of the text.</summary>
    [GeneratedRegex(@"^(?:(?:>\s*)+)?(?:(?:#{1,6}|[-*+]|[0-9]{1,5}[.)])\s+(?:\[[xX ]\]\s+)?)?", Plain, Timeout)]
    internal static partial Regex LinePrefix { get; }

    /// <summary>
    /// Diffs, prompts, assignments, statements, calls, stack traces and table rules outside of a fenced block. "return 结果;" is
    /// one, but "return 之前要检查;" and "-  删除这个功能" only begin like that. So does a sentence behind a bullet with several spaces,
    /// and one with Chinese punctuation outside of quotes.
    /// </summary>
    [GeneratedRegex(
        @"^(?:(?:diff --git |@@ |(?:--- |\+\+\+ |[+-](?>\s{2,})(?!(?:[A-Z][a-z]*|\x60[^\x60]+\x60)\s+[a-z]+\s|\*\*\w|\[[^\]]+\]\()|\$ |PS [^>]+> )(?!" + Foreign + "))"
        + @"|(?:[a-zA-Z0-9_.-]+\s*=\s*[\[{""']|(?:const|class|struct|import|namespace|return|using|fn|var|def|let|void|public|protected|private|function|enum|#include|#pragma)(?>\s+)(?!" + Foreign + @"(?!\w*\s*=|\w{0,3}[;:({]))(?!(?:""[^""]*""|'[^']*'|[^""'，。！？；：、（）])*[，。！？；：、（）])).*[;{}():""']\s*$"
        + @"|[a-zA-Z_][a-zA-Z0-9_.:<>\-]*\((?:""[^""]*""|'[^']*'|[^""'-[\p{L}-[a-zA-Z]]])*\)[;,]?$"
        + @"|(?:#|//|/\*|\* /)?\s*(?:[A-Z]+\w*Exception: (?!" + Foreign + @")|at [\w.]+\()|(?:\|? *:?-{3,}:? *)+\|?$)", Plain, Timeout)]
    internal static partial Regex CodeLine { get; }

    [GeneratedRegex(
        @"^(?:git|p4|npm|npx|pnpm|yarn|brew|cargo|pip|dotnet|python3?|cmake|curl|ssh|node|cd|powershell|pwsh|codex|orca|t3)\s+[a-zA-Z0-9_\-./:]+(?:\s+.*)?$", Plain, Timeout)]
    internal static partial Regex CommandLine { get; }

    /// <summary>
    /// A sentence that merely starts with a command, such as "npm run build failed", "git stores the content of every file"
    /// or "npm run build之后白屏". Quoted words do not make one.
    /// </summary>
    [GeneratedRegex(@"^(?:""[^""]*""|'[^']*'|“[^”]*”|「[^」]*」|[^""'“「])*?(?:" + Foreign + @"|\s(?:is|are|was|has|have|can|does|will|failed|shows|returned|reports|the|your|this|that|its|of|and|with|which|when|because)(?=[.,;:!?]?(?:\s|$)))", Plain, Timeout)]
    internal static partial Regex ProseAfterCommand { get; }

    /// <summary>How Orca sends a comment on a line of a diff. Quotes, backslashes and line breaks in it are escaped.</summary>
    [GeneratedRegex(@"^(?<before>User comment: "")(?<words>(?:\\.|[^""\\])*)(?<after>""\s*)$", Plain, Timeout)]
    internal static partial Regex DiffComment { get; }

    [GeneratedRegex(@"((?<!\\)\|)", Plain, Timeout)]
    internal static partial Regex TableBorder { get; }

    // ---- a whole prompt

    /// <summary>
    /// A command of the AI tool in front of a prompt, as in "/review 检查这次的改动". The words behind it are the user's own, except
    /// for the new title of a chat, which is not meant for the AI.
    /// </summary>
    [GeneratedRegex(@"\A\s*/(?:(?<title>rename|name|title)(?![\w:.\-/])|[A-Za-z][A-Za-z0-9_:.\-]*(?=\s|\z))\s*", Plain, Timeout)]
    internal static partial Regex Command { get; }

    /// <summary>A prompt that is entirely in quotes. Within a sentence, quoted words such as the text of a button stay as they are.</summary>
    [GeneratedRegex(@"\A(?<before>\s*(?:“(?=[^“”]*”\s*\z)|「(?=[^「」]*」\s*\z)|""(?=[^""]*""\s*\z)))(?<words>.*)(?<after>[”」""]\s*)\z", Plain | RegexOptions.Singleline, Timeout)]
    internal static partial Regex WholeQuote { get; }

    // ---- inside a line

    /// <summary>Everything that is replaced by [X1], [X2]… before the model sees the line.</summary>
    [GeneratedRegex(
        $$"""
            # inline code
            (?<ticks>\x60+)(?:(?!\k<ticks>)[^\r\n])+\k<ticks>
            # links and images: the visible text is translated on its own. "[前端][登录]" is no link
            |!?\[(?<readable>(?>(?:\\.|[^\]\\\r\n]+)*))\](?:\((?:\\.|[^()\\\r\n]|\((?:\\.|[^()\\\r\n])*\))*\)|\[[\x20-\x7e-[\]]]*\])
            # __bold__ and _italic_, but neither snake_case nor "__init__.py"
            |(?<![a-zA-Z0-9_])(?<em>__|_)(?<readable>[^\s_](?:[^_\r\n]*?[^\s_])?)\k<em>(?![a-zA-Z0-9_]|\.[a-zA-Z])
            # ***strong***, **bold**, ~~struck~~ and *italic*
            |(?<em>\*\*\*|\*\*|~~|\*)(?<readable>[^\s*~](?:[^*~\r\n]*?[^\s*~])?)\k<em>
            # the target of a link whose text spans several pieces
            |\]\((?:[^()\r\n]|\([^()\r\n]*\))*\)
            # a file in a project, also with a line number. Some folder or the file itself can have a name in another language
            |(?<![A-Za-z0-9_.@~\-/\\])[A-Za-z0-9_.@~\-]+[/\\](?:(?![\w.@~\-]*\.[A-Za-z0-9]+{{Foreign}})[\w.@~\-]+[/\\])*(?:(?:[A-Za-z0-9_.\-]+(?<!\.{{FileType}})(?!{{NameBorders.BehindPath}}))?{{Foreign}}[\w.\-]*?{{NameBorders.Addition}}|[A-Za-z0-9_.\-]*?)\.{{FileType}}(?::[0-9]+){0,2}(?![A-Za-z0-9_])
            # the same without an English folder in front. "作业-2.pdf", "试题A.pdf" and "日志v1.2.md" are names, but "重写a.cs" is not,
            # "把/home/me/a.cs" is a path behind a word, and "所有.cs" means a type of files
            |(?:(?<![\w\p{Nl}.@~\-/\\])|\G)(?=[\w\p{Nl}.\-/\\]*{{NameBorders.Addition}}\.[A-Za-z])(?<before>(?>(?:\G(?<!^)(?:[和与及跟或]|以及|还有|或者))?(?:{{NameBorders.BeforeFileName}})?))(?<file>(?:[A-Za-z0-9_\-]{0,60}(?={{Foreign}})[\w\--[a-zA-Z]]{1,60}[/\\](?!(?:home|var|etc|usr|opt|tmp|mnt|media|srv|root|private|Users|Volumes|Applications|Library|System)/)(?:[\w.\-]{1,80}[/\\]){0,20}[\w.\-]{1,80}?|(?!(?>(?:{{NameBorders.BeforeFileType}}){1,8})\.){{NameBorders.Sign}}{0,80}{{Foreign}}(?:(?:[vV]?[0-9]+[A-Za-z]?|[_\-](?!_)[A-Za-z0-9_\-]*)(?:[._\-][0-9]+)*|[A-Z](?=[(（.](?!(?:cs|js|ts|java|py)(?![A-Za-z]))))?){{NameBorders.Addition}}(?<!{{NameBorders.NoEndOfName}})\.(?!env(?![A-Za-z0-9_])){{FileType}})(?![A-Za-z0-9_])
            # numbers with a scale
            |{{Amount.Pattern}}
            # identifiers with hyphens, language names
            |(?<![A-Za-z0-9_])(?:[A-Z0-9]{2,}(?:-[a-zA-Z0-9]+)+|C\+\+\d*|C\#)(?![A-Za-z0-9_])
            # names that begin with a dot: ".NET", files, types of files and classes in CSS, but neither folders nor calls
            |(?<![A-Za-z0-9_.)\]])(?>\.[A-Za-z][A-Za-z0-9_\-]*(?:\.[A-Za-z0-9_\-]+)*)(?![/\\(])
            # quoted text
            |「[^」\r\n]+」|“[^”\r\n]+”|"(?:\\.|[^"\\\r\n])*"
            # commands named in a sentence
            |(?<![a-zA-Z0-9_])(?:git\s+(?:add|branch|checkout|cherry-pick|clone|commit|diff|fetch|log|merge|pull|push|rebase|reset|restore|revert|show|stash|status|switch|worktree)|(?:npm|pnpm|yarn|cargo|dotnet)\s+(?:build|install|publish|restore|run|test)|p4\s+(?:sync|edit|revert|submit|changes|opened))(?![a-zA-Z0-9_])
            # HTML tags and web addresses
            |<(?!{{Foreign}})[^<>\r\n]{1,600}>|(?<path>(?:https?|file|ftp)://[^\s<>""'\x60，。；！？、）》\]\u3400-\u9fff]*)
            # absolute and relative paths. Behind a Chinese word, "/" can also mean "or"
            |(?<path>(?:(?<![A-Za-z0-9])[A-Za-z]:[\\/]|\\\\|\.{1,2}/|~/|(?<![\w/])/(?!/)|(?<={{Foreign}})/(?=[A-Za-z0-9_.\-]+/[\w.\-]))[\w.:@%+~\-\\/]+)
            # paths inside a project
            |(?<path>(?<![A-Za-z0-9_])[A-Za-z0-9_.@~\-]+(?:[/\\][A-Za-z0-9_.@~\-]+)+)
            # variables and templates
            |(?<path>(?:\$|@)[\w./:\-][\w./\\:\-]*|%[A-Za-z_]\w*%(?:[/\\][\w.@~+\-]+)*)|\$\{[^}\r\n]*\}|(?:\{\{.*?\}\})
            # e-mail addresses
            |[a-zA-Z0-9_+.%-]+@[a-zA-Z0-9_.\-]+\.[a-zA-Z]{2,}
            # calls, member access, file names, camelCase, PascalCase, ALLCAPS and snake_case
            |(?<![A-Za-z0-9_])(?:[A-Za-z_][a-zA-Z0-9_]*(?:(?:\.|::|->)[a-zA-Z0-9_]+)*\((?:{{Argument}}|\((?:{{Argument}})*\))*\)|[a-zA-Z0-9_\-]+(?:(?:\.|::|->)[a-zA-Z0-9_\-]+)+(?::[0-9]+)?|[a-z0-9]+[A-Z][A-Za-z0-9_]*|[A-Z]+[A-Za-z0-9]*[a-z]+[A-Z][A-Za-z0-9_]*|[A-Z]{2,}[A-Za-z0-9_]*|[a-zA-Z_][a-zA-Z0-9_]*?(?:_[a-zA-Z0-9]+)+)(?![a-zA-Z0-9_])
            # command-line options and access tokens
            |--[a-zA-Z][a-zA-Z0-9_\-]*(?:=[^,，。\s]+)?|(?:sk-|ghp_|github_pat_|glpat-)[A-Za-z0-9_\-]{10,}
            # long hashes, stray emphasis marks, text that already looks like a token
            |(?:[A-Za-z0-9+/=\-_]{25,})|(?:\*\*|__|~~)|\[X\d+\]
            # numbers with units, but not those of a date: languages order and name its parts differently
            |(?<![A-Za-z0-9_])(?!\d{1,2}\s+(?:of\s+)?{{MonthName}}\b|(?:\d{4}\s*年\s*)?\d{1,2}\s*月|(?<=\d\s*月\s*)\d{1,2}\s*[日号])
             (?<!\b{{MonthName}}\.?\s+(?:\d{1,2}(?:st|nd|rd|th)?,\s+)?)[-+]?(?:0x[0-9A-Fa-f]+|(?:\d{1,3}(?:,\d{3})+(?!\d)|\d+)(?:[.\u066b\u066c]\d+)*(?:[eE][-+]?\d+)?(?:[%\u066a]|ms|[kKMGT]i?B|[kKMG]?[hH]z|fps|px|[smh])?)(?![A-Za-z0-9_])
            # reference markers, emoji and symbols
            |[\uE000]\d+[\uE001]|(?:[\uD800-\uDBFF][\uDC00-\uDFFF])|[\u2600-\u27bf]\ufe0f?
        """, Plain | RegexOptions.IgnorePatternWhitespace, Timeout)]
    internal static partial Regex Protected { get; }

    [GeneratedRegex(@"\[X(\d+)\]", Plain, Timeout)]
    internal static partial Regex Token { get; }

    /// <summary>
    /// Where a path ends that words of a language without spaces follow directly: behind the type of a file, before one of the
    /// <see cref="NameBorders"/>, or before so many letters that they must be a sentence. A path of Linux or of a web address ends with
    /// its last English letter. None of this is true if the path goes on after these words.
    /// </summary>
    [GeneratedRegex(
        @"(?:(?<=[\w\-)]\.[A-Za-z][A-Za-z0-9]{0,9})(?=" + Foreign + ")"
        + @"|(?<=[A-Za-z0-9_\-).])(?=" + NameBorders.BehindPath + "|" + Foreign + "{10})|(?<=" + Foreign + ")(?=" + NameBorders.BehindForeignName + ")"
        + @"|(?<=[/\\])(?=" + NameBorders.BehindFolder + @")|(?<=^(?:/|~/|\.{1,2}/)[\w.:@%+~\-/]*[A-Za-z0-9_\-])(?=" + Foreign + @"))(?!\w*[/\\])", Plain, Timeout)]
    internal static partial Regex EndOfPath { get; }

    [GeneratedRegex(Foreign, Plain, Timeout)]
    internal static partial Regex ForeignLetter { get; }

    [GeneratedRegex(@"[\u3400-\u9fff\uf900-\ufaff]", Plain, Timeout)]
    internal static partial Regex Han { get; }

    [GeneratedRegex(@"\p{L}", Plain, Timeout)]
    internal static partial Regex Letter { get; }

    [GeneratedRegex(@"[^\P{L}\u3400-\u9fff\uf900-\ufaff]", Plain, Timeout)]
    internal static partial Regex LetterOtherThanHan { get; }

    // ---- wording that needs a hint or a check

    [GeneratedRegex(@"\b(?:tests?|checks?|specs?)\b", IgnoreCase, Timeout)]
    internal static partial Regex TestReport { get; }

    [GeneratedRegex(@"(?:不要|不得|不能|禁止|不允许|别|切勿|无需)提交(?=[，。,！!.？?；;\s]|代码|更改|改动|修改|$)", Plain, Timeout)]
    internal static partial Regex CommitProhibited { get; }

    /// <summary>
    /// The signs for "do not" also occur in other words. "要不要改" is a question, and in "级别", "分别" or "识别" the second one means
    /// something else, unless the first one still belongs to the word before: "这部分别改" and "工作区别动" are prohibitions again.
    /// </summary>
    [GeneratedRegex(
        @"(?:禁止|严禁|(?<!舍)不得|(?<!要)不要|(?<!允)不允许|(?<!准)不准|切勿|(?<!特|[差判鉴辨甄]|(?<![部成十积得评拆划])分|(?<![知常意共认标])识|(?<![升降等上下])级|(?<![时作存地社分])区|(?<=^|把|将|户|色|[\s，。、；：])性|(?<![这那哪几两每各整单多某上下一二三四五六七八九十0-9])个|(?<![这那父子基各该此个])类)别)"
        + @"(?:擅自|直接|自动|随意|自行|再|去|先)*\s*(?:增|删|写|改|动|更|覆|发|调|创|运|执|安装|重|推|提|保存|暂存|合并|修|清|还原|回滚|启动|触|上传|下载|公开|编译|测试)", Plain, Timeout)]
    internal static partial Regex Prohibition { get; }

    [GeneratedRegex(
        @"\b(?:no|not|none|nothing|neither|nor|never|cannot|without|stop|leave|avoid\w*|prohibit\w*|forbid\w*|disallow\w*|banned|refrain|skip|unchanged|untouched|unmodified|intact|unnecessary|as[- ]is)\b|n['’]t\b", IgnoreCase, Timeout)]
    internal static partial Regex Negation { get; }

    [GeneratedRegex(@"\b(?:do not|don['’]t|never|not)\s+(?:do not|don['’]t|never|not)\b", IgnoreCase, Timeout)]
    internal static partial Regex DoubleNegation { get; }

    // ---- signs of a broken translation

    [GeneratedRegex(@"<\|[^>\r\n]{1,100}\|>|<｜[^＞\r\n]{1,100}｜>", Plain, Timeout)]
    internal static partial Regex ControlToken { get; }

    [GeneratedRegex(@"([\p{L}\p{M}]{1,16})(?:[^\p{L}\p{M}]*\1){5,}", Plain, Timeout)]
    internal static partial Regex Repetition { get; }

    [GeneratedRegex(@"(?<![a-zA-Z0-9])[-+]?(?:\d{1,3}(?:,\d{3})+(?!\d)|\d+)(?:[.]\d+)*(?![a-zA-Z0-9])", Plain, Timeout)]
    internal static partial Regex Number { get; }

    /// <summary>"3rd" and names of months. Other languages can write both as plain numbers.</summary>
    [GeneratedRegex(@"(?<![a-zA-Z0-9])(?<ordinal>\d+)(?:st|nd|rd|th)\b|\b" + MonthName + @"\b", Plain, Timeout)]
    internal static partial Regex NamedNumber { get; }
}
