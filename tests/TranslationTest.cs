using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>Begins every test with default settings, without stored chats and translations, and with a model that only has its rules.</summary>
internal abstract partial class TranslationTest
{
    private protected static FakeModel Model => TestHome.Model;

    private protected static Options Settings => new() { Backend = "openai", ApiUrl = Model.Address, ApiModel = "fake", ApiKeyEnv = "" };

    private protected static Translator Translator => new(SettingsStore.Load());

    [TestInitialize]
    public void Reset()
    {
        Model.Reset();
        foreach (var folder in new[] { Install.Originals, Install.Cache })
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        File.Delete(Install.Languages);
        SettingsStore.Save(Settings);
    }

    /// <summary>What the AI receives instead of this prompt.</summary>
    private protected static Task<string> Send(string prompt) => Translator.TranslatePrompt(prompt, default);

    /// <summary>What the user reads instead of this answer.</summary>
    private protected static Task<string> Show(string answer) => Translator.TranslateReply(answer, default);

    private protected static void AssertNoChinese(string text) => Assert.IsFalse(TextPatterns.Han.IsMatch(text), "Chinese is left: " + text);

    /// <summary>The model gets to see everything but the parts in 〔〕, and these arrive as they were written.</summary>
    private protected static async Task AssertProtected(string marked)
    {
        var parts = Mark.Matches(marked).Select(mark => mark.Groups[1].Value).ToList();
        var sent = await Send(Mark.Replace(marked, "$1"));
        var number = 0;
        Assert.AreEqual(Mark.Replace(marked, _ => $"[X{++number}]"), string.Join(" / ", Model.Seen));
        foreach (var part in parts) Assert.Contains(part, sent);
        AssertNoChinese(parts.Aggregate(sent, (text, part) => text.Replace(part, "")));
    }

    [GeneratedRegex("〔([^〕]*)〕")]
    private static partial Regex Mark { get; }
}
