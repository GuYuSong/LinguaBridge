namespace LinguaBridge;

/// <summary>What a text is translated into and, if known, from.</summary>
/// <param name="Target">The language of the result.</param>
/// <param name="Source">
/// For a prompt, the language the user writes in. For an answer only a hint: the AI may reply in any language.
/// </param>
/// <param name="IsPrompt">The text is on its way to the AI, so a wrong result must stop it from being sent.</param>
/// <param name="IsAnswer">The text is only read. A sentence whose translation is refused stays as it is, and the others do not suffer from it.</param>
internal readonly record struct Direction(Language Target, Language? Source = null, bool IsPrompt = false, bool IsAnswer = false)
{
    /// <summary>Whether there is anything to translate. A shared alphabet does not prove that an answer is already translated.</summary>
    internal bool AppliesTo(string text)
    {
        if (IsPrompt) return Source!.AppearsIn(text);
        if (Target.Code == "zh" && Source is { IsChinese: false }) return TextPatterns.LetterOtherThanHan.IsMatch(text);
        return TextPatterns.Letter.IsMatch(text);
    }
}
