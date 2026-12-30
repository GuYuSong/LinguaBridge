using System.Diagnostics.CodeAnalysis;

namespace LinguaBridge;

internal static class Glossary
{
    internal static Dictionary<string, string> Default => new()
    {
        ["缺陷"] = "bug",
        ["合并请求"] = "merge request",
        ["暂存区"] = "staging area",
        ["工作树"] = "worktree"
    };

    internal static void Validate([NotNull] Dictionary<string, string>? terms)
    {
        if (terms == null || terms.Count > 500 || terms.Any(pair => !IsTerm(pair.Key) || !IsTerm(pair.Value)))
            throw new BridgeError("每组语言最多 500 条术语，两侧均需填写，单条不超过 120 字且不能换行");
    }

    static bool IsTerm(string? text) => !string.IsNullOrWhiteSpace(text) && text.Length <= 120 && !text.Any(char.IsControl);
}
