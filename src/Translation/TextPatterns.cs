using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>What counts as code, which parts of a line stay as they are, and what a plausible translation looks like.</summary>
internal static partial class TextPatterns
{
    const RegexOptions Plain = RegexOptions.CultureInvariant, IgnoreCase = Plain | RegexOptions.IgnoreCase;

    /// <summary>In milliseconds. A safety net against runaway matching, long enough for a computer that is busy compiling.</summary>
    internal const int Timeout = 2000;

    const string MonthName = "(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|June?|July?|Aug(?:ust)?|Sep(?:t(?:ember)?)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)";

    // ---- lines

    [GeneratedRegex(@"[^\r\n]+|\r\n|\n|\r", Plain, Timeout)]
    internal static partial Regex Line { get; }

    [GeneratedRegex(@"^\s*(?:>\s*)*(\x60{3,}|~{3,})", Plain, Timeout)]
    internal static partial Regex Fence { get; }

    /// <summary>Quote marks, headings, list bullets and check boxes in front of the text.</summary>
    [GeneratedRegex(@"^(?:(?:>\s*)+)?(?:(?:#{1,6}|[-*+]|[0-9]{1,5}[.)])\s+(?:\[[xX ]\]\s+)?)?", Plain, Timeout)]
    internal static partial Regex LinePrefix { get; }

    /// <summary>Diffs, prompts, assignments, statements, calls, stack traces and table rules outside of a fenced block.</summary>
    [GeneratedRegex(
        @"^(?:(?:diff --git |@@ |--- |\+\+\+ |[+-]\s{2,}|\$ |PS [^>]+> )|(?:[a-zA-Z0-9_.-]+\s*=\s*[\[{""']|(?:const|class|struct|import|namespace|return|using|fn|var|def|let|void|public|protected|private|function|enum|#include|#pragma)\s+).*[;{}():""']\s*$|[a-zA-Z_][\w.:<>\-]*\(.*\)[;,]?$|(?:#|//|/\*|\* /)?\s*(?:[A-Z]+\w*Exception: |at [\w.]+\()|(?:\|? *:?-{3,}:? *)+\|?$)", Plain, Timeout)]
    internal static partial Regex CodeLine { get; }

    [GeneratedRegex(
        @"^(?:git|p4|npm|npx|pnpm|yarn|cargo|pip|dotnet|python3?|cmake|curl|ssh|node|cd|powershell|pwsh|codex|orca|t3)\s+[a-zA-Z0-9_\-./:]+(?:\s+.*)?$", Plain, Timeout)]
    internal static partial Regex CommandLine { get; }

    /// <summary>A sentence that merely starts with a command, such as "npm run build failed".</summary>
    [GeneratedRegex(@"\s(?:[\u3400-\u9fff]|is |was |can |does |will |failed |shows |returned |reports )", Plain, Timeout)]
    internal static partial Regex ProseAfterCommand { get; }

    [GeneratedRegex(@"((?<!\\)\|)", Plain, Timeout)]
    internal static partial Regex TableBorder { get; }

    // ---- inside a line

    /// <summary>Everything that is replaced by [X1], [X2]… before the model sees the line.</summary>
    [GeneratedRegex(
        $$"""
            # inline code
            (?<ticks>\x60+)(?:(?!\k<ticks>)[^\r\n])+\k<ticks>
            # links and images: the visible text is translated on its own
            |!?\[(?<readable>(?:\\.|[^\]\\\r\n])*)\](?:\((?:\\.|[^()\\\r\n]|\((?:\\.|[^()\\\r\n])*\))*\)|\[[^\]\r\n]*\])
            # __bold__ and _italic_, but not snake_case
            |(?<![a-zA-Z0-9_])(?<em>__|_)(?<readable>[^\s_](?:[^_\r\n]*?[^\s_])?)\k<em>(?![a-zA-Z0-9_])
            # ***strong***, **bold**, ~~struck~~ and *italic*
            |(?<em>\*\*\*|\*\*|~~|\*)(?<readable>[^\s*~](?:[^*~\r\n]*?[^\s*~])?)\k<em>
            # the target of a link whose text spans several pieces
            |\]\((?:[^()\r\n]|\([^()\r\n]*\))*\)
            # identifiers with hyphens, language names, dot files
            |(?<![A-Za-z0-9_])(?:[A-Z0-9]{2,}(?:-[a-zA-Z0-9]+)+|C\+\+\d*|C\#|\.NET|\.gitignore|\.env(?:\.[a-zA-Z0-9_\-]+)?)(?![A-Za-z0-9_])
            # quoted text
            |「[^」\r\n]+」|“[^”\r\n]+”|"(?:\\.|[^"\\\r\n])*"
            # commands named in a sentence
            |(?<![a-zA-Z0-9_])(?:git\s+(?:add|branch|checkout|cherry-pick|clone|commit|diff|fetch|log|merge|pull|push|rebase|reset|restore|revert|show|stash|status|switch|worktree)|(?:npm|pnpm|yarn|cargo|dotnet)\s+(?:build|install|publish|restore|run|test)|p4\s+(?:sync|edit|revert|submit|changes|opened))(?![a-zA-Z0-9_])
            # HTML tags and web addresses
            |<[^<>\r\n]{1,600}>|(?:https?|file|ftp)://[^\s<>""'\x60，。；！？、）》\]\u3400-\u9fff]+
            # absolute and relative paths
            |(?:[A-Za-z]:[\\/]|\\\\|\.{1,2}/|~/|(?<![\w])/(?!/))[\w.:@%+~\-\\/]+
            # paths inside a project
            |(?<![A-Za-z0-9_])[A-Za-z0-9_.@~\-]+(?:[/\\][A-Za-z0-9_.@~\-]+)+
            # variables and templates
            |(?:\$|@)[\w./:\-]+|\$\{[^}\r\n]*\}|(?:\{\{.*?\}\})|%[A-Za-z_]\w*%
            # e-mail addresses
            |[a-zA-Z0-9_+.%-]+@[a-zA-Z0-9_.\-]+\.[a-zA-Z]{2,}
            # calls, member access, file names, camelCase, PascalCase, ALLCAPS and snake_case
            |(?<![A-Za-z0-9_])(?:[A-Za-z_][a-zA-Z0-9_]*(?:(?:\.|::|->)[a-zA-Z0-9_]+)*\((?:[^()\r\n]|\([^()\r\n]*\))*\)|[a-zA-Z0-9_\-]+(?:(?:\.|::|->)[a-zA-Z0-9_\-]+)+(?::[0-9]+)?|[a-z0-9]+[A-Z][A-Za-z0-9_]*|[A-Z]+[A-Za-z0-9]*[a-z]+[A-Z][A-Za-z0-9_]*|[A-Z]{2,}[A-Za-z0-9_]*|[a-zA-Z_][a-zA-Z0-9_]*?(?:_[a-zA-Z0-9]+)+)(?![a-zA-Z0-9_])
            # command-line options and access tokens
            |--[a-zA-Z][a-zA-Z0-9_\-]*(?:=[^,，。\s]+)?|(?:sk-|ghp_|github_pat_|glpat-)[A-Za-z0-9_\-]{10,}
            # long hashes, stray emphasis marks, text that already looks like a token
            |(?:[A-Za-z0-9+/=\-_]{25,})|(?:\*\*|__|~~)|\[X\d+\]
            # numbers with units, but not those of a date: languages order and name its parts differently
            |(?<![A-Za-z0-9_])(?!\d{1,2}\s+(?:of\s+)?{{MonthName}}\b|(?:\d{4}\s*年\s*)?\d{1,2}\s*月|(?<=\d\s*月\s*)\d{1,2}\s*[日号])
             (?<!\b{{MonthName}}\.?\s+(?:\d{1,2}(?:st|nd|rd|th)?,\s+)?)[-+]?(?:0x[0-9A-Fa-f]+|\d+(?:[.\u066b\u066c]\d+)*(?:[eE][-+]?\d+)?(?:[%\u066a]|ms|[kKMGT]i?B|[kKMG]?[hH]z|fps|px|[smh])?)(?![A-Za-z0-9_])
            # reference markers, emoji and symbols
            |[\uE000]\d+[\uE001]|(?:[\uD800-\uDBFF][\uDC00-\uDFFF])|[\u2600-\u27bf]\ufe0f?
        """, Plain | RegexOptions.IgnorePatternWhitespace, Timeout)]
    internal static partial Regex Protected { get; }

    [GeneratedRegex(@"\[X(\d+)\]", Plain, Timeout)]
    internal static partial Regex Token { get; }

    /// <summary>A file extension directly followed by Chinese, Japanese or Korean text that is not part of the name.</summary>
    [GeneratedRegex(
        @"(?i)\.(?:cs|cpp|h|hpp|py|ts|tsx|js|json|md|uasset|ini|log|txt|sln|uproject|png|dll|exe)(?=[\u3040-\u30ff\u3400-\u9fff\uac00-\ud7af])", Plain, Timeout)]
    internal static partial Regex FileNameEnd { get; }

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

    [GeneratedRegex(
        @"(?:禁止|严禁|不得|不要|不允许|不准|切勿|别)(?:擅自|直接|自动|随意|自行|再|去|先)*\s*(?:增|删|写|改|动|更|覆|发|调|创|运|执|安装|重|推|提|保存|暂存|合并|修|清|还原|回滚|启动|触|上传|下载|公开|编译|测试)", Plain, Timeout)]
    internal static partial Regex Prohibition { get; }

    [GeneratedRegex(
        @"\b(?:no|not|never|cannot|without|avoid\w*|prohibit\w*|forbid\w*|refrain|skip|unchanged|untouched|unmodified|intact|unnecessary|as[- ]is)\b|n['’]t\b", IgnoreCase, Timeout)]
    internal static partial Regex Negation { get; }

    [GeneratedRegex(@"\b(?:do not|don['’]t|never|not)\s+(?:do not|don['’]t|never|not)\b", IgnoreCase, Timeout)]
    internal static partial Regex DoubleNegation { get; }

    // ---- signs of a broken translation

    [GeneratedRegex(@"<\|[^>\r\n]{1,100}\|>|<｜[^＞\r\n]{1,100}｜>", Plain, Timeout)]
    internal static partial Regex ControlToken { get; }

    [GeneratedRegex(@"([\p{L}\p{M}]{1,16})(?:[^\p{L}\p{M}]*\1){5,}", Plain, Timeout)]
    internal static partial Regex Repetition { get; }

    [GeneratedRegex(@"(?<![a-zA-Z0-9])[-+]?\d+(?:[.]\d+)*(?![a-zA-Z0-9])", Plain, Timeout)]
    internal static partial Regex Number { get; }

    /// <summary>"3rd" and names of months. Other languages can write both as plain numbers.</summary>
    [GeneratedRegex(@"(?<![a-zA-Z0-9])(?<ordinal>\d+)(?:st|nd|rd|th)\b|\b" + MonthName + @"\b", Plain, Timeout)]
    internal static partial Regex NamedNumber { get; }
}
