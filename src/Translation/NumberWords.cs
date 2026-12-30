using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// The numbers a text names in words, such as "一百", "one hundred", "3rd" and "May". A translation may have digits where the
/// text has words, and the other way round. Where a word can be read in more than one way, all of them count.
/// </summary>
internal static partial class NumberWords
{
    const string Months = "JanFebMarAprMayJunJulAugSepOctNovDec", ChineseDigits = "零一二三四五六七八九";

    static readonly Dictionary<string, decimal> EnglishScales = new()
    {
        ["dozen"] = 12, ["hundred"] = 100, ["thousand"] = 1_000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000, ["trillion"] = 1_000_000_000_000
    };

    static readonly Dictionary<string, decimal> EnglishValues = new[]
        {
            Count("zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen", 0, 1),
            Count("first second third fourth fifth sixth seventh eighth ninth tenth eleventh twelfth", 1, 1),
            Count("thirteenth fourteenth fifteenth sixteenth seventeenth eighteenth nineteenth", 13, 1),
            Count("twenty thirty forty fifty sixty seventy eighty ninety", 20, 10),
            Count("twentieth thirtieth fortieth fiftieth sixtieth seventieth eightieth ninetieth", 20, 10),
            Count("no none nothing", 0, 0), Count("a an another single once", 1, 0), Count("both twice double pair couple", 2, 0), Count("triple", 3, 0)
        }
        .SelectMany(words => words).ToDictionary();

    static IEnumerable<KeyValuePair<string, decimal>> Count(string words, int first, int step) =>
        words.Split(' ').Select((word, position) => KeyValuePair.Create(word, (decimal)(first + position * step)));

    [GeneratedRegex("[零〇一二两兩三四五六七八九十百千万萬亿億]+", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex ChineseNumber { get; }

    /// <summary>"两点五".</summary>
    [GeneratedRegex("(?<whole>[零〇一二两兩三四五六七八九十百千]+)点(?<fraction>[零〇一二三四五六七八九]+)(?!十)", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex ChineseDecimal { get; }

    /// <summary>"三成" and "三割" are 30 percent, and "八折" are 20 percent off or 80 percent of the price.</summary>
    [GeneratedRegex("(?<tenths>[一二两三四五六七八九])[成折割]", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex ChineseTenths { get; }

    /// <summary>"10w" is short for ten times "万", and "5k" for five thousand. Whether watts are meant instead is up to the translation.</summary>
    [GeneratedRegex(@"(?<![A-Za-z0-9.])(?<digits>[0-9]{1,15}(?:\.[0-9]+)?)(?<scale>[wWkK])(?![A-Za-z0-9])", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex Shorthand { get; }

    /// <summary>The number in "vue3" and "jdk17", which a translation may separate from its name.</summary>
    [GeneratedRegex("(?<=[A-Za-z])[0-9]{1,15}|(?<![0-9.])[0-9]{1,15}(?=[A-Za-z])", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex InName { get; }

    /// <summary>Words, and the signs that separate them.</summary>
    [GeneratedRegex(@"[A-Za-z]+|[^\sA-Za-z\-]", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex EnglishWord { get; }

    /// <summary>Whether the number words of a language are known here. In others, nobody can tell where a new number comes from.</summary>
    internal static bool AreKnownIn(Language? language) => language is null or { IsChinese: true } or { Code: "en" or "ja" };

    /// <summary>All of them in digits, as <see cref="Amount.Plain"/> writes them.</summary>
    internal static List<string> In(string text)
    {
        List<decimal> values = [];
        try
        {
            values.AddRange(Chinese(text));
            values.AddRange(English(text));
        }
        catch (OverflowException) { /* Not a number that anybody would write. */ }
        // "两年半", "half an hour", "三点半" and "half of them".
        if (text.Contains('半') || text.Contains("half", StringComparison.OrdinalIgnoreCase))
            values.AddRange([.. values.Select(value => value + 0.5m), 0.5m, 30, 50]);
        if (text.Contains("quarter", StringComparison.OrdinalIgnoreCase)) values.AddRange([4, 15, 25]);
        values.AddRange(Shorthand.Matches(text).Select(number =>
            Amount.Parse(number.Groups["digits"].Value) * (number.Groups["scale"].Value is "w" or "W" ? 10_000 : 1_000)));
        values.AddRange(TextPatterns.NamedNumber.Matches(text).Select(name => name.Groups["ordinal"] is { Success: true, Length: < 16 } ordinal
            ? Amount.Parse(ordinal.Value)
            : Months.IndexOf(name.Value[..3], StringComparison.Ordinal) / 3 + 1));
        values.AddRange(InName.Matches(text).Select(number => Amount.Parse(number.Value)));
        return values.ConvertAll(Amount.Plain);
    }

    // ---- Chinese, and the same signs in Japanese

    static int DigitOf(char sign) => sign switch { '〇' => 0, '两' or '兩' => 2, _ => ChineseDigits.IndexOf(sign) };

    static IEnumerable<decimal> Chinese(string text)
    {
        foreach (Match match in ChineseNumber.Matches(text))
        {
            var digits = match.Value.TakeWhile(sign => DigitOf(sign) >= 0).Select(DigitOf).ToList();
            var scales = match.Value[digits.Count..];
            if (digits.Count > 15) continue;
            yield return scales == "" ? digits.Aggregate(0m, (value, digit) => value * 10 + digit) : ValueOf(match.Value);
            // "三五个" are three to five, and "两三百" are two hundred to three hundred.
            if (digits.Count < 2 || scales.Any(sign => DigitOf(sign) >= 0)) continue;
            foreach (var digit in digits) yield return scales.Aggregate((decimal)digit, (value, sign) => value * Amount.ScaleOf(sign));
        }
        foreach (Match match in ChineseDecimal.Matches(text))
            if (match.Length <= 15)
                yield return ValueOf(match.Groups["whole"].Value)
                    + match.Groups["fraction"].Value.Reverse().Aggregate(0m, (value, sign) => (value + DigitOf(sign)) / 10);
        foreach (Match match in ChineseTenths.Matches(text))
        {
            yield return DigitOf(match.Value[0]) * 10;
            yield return 100 - DigitOf(match.Value[0]) * 10;
        }
    }

    /// <summary>"三万五千", "一百零五", and "一千五" for 1500.</summary>
    static decimal ValueOf(string number)
    {
        decimal total = 0, section = 0, digit = 0, last = 10;
        foreach (var sign in number)
        {
            if (DigitOf(sign) is var value and >= 0)
            {
                digit = value;
                if (value == 0) last = 10;
                continue;
            }
            last = Amount.ScaleOf(sign);
            if (last < 10_000) section += Math.Max(digit, 1) * last;
            else
            {
                var amount = section + digit;
                total = last == 10_000 ? total + Math.Max(amount, 1) * last : Math.Max(total + amount, 1) * last;
                section = 0;
            }
            digit = 0;
        }
        return total + section + digit * last / 10;
    }

    // ---- English

    static IEnumerable<decimal> English(string text)
    {
        decimal total = 0, part = 0;
        var isOpen = false;
        foreach (var word in EnglishWord.Matches(text).Select(match => match.Value.ToLowerInvariant()).Append("."))
        {
            if (word == "and" && (part >= 100 || total > 0)) continue; // one hundred and five
            var stem = word.Length > 3 ? word.TrimEnd('s') : word;
            if (EnglishScales.TryGetValue(stem, out var scale))
            {
                part = Math.Max(part, 1) * scale;
                if (scale > 100) (total, part) = (total + part, 0);
                isOpen = true;
            }
            else if (EnglishValues.TryGetValue(stem, out var value))
            {
                // "one hundred five" and "twenty-five" are one number, "one two" are two.
                if (isOpen && part % 100 != 0 && !(value < 10 && part % 10 == 0 && part % 100 >= 20))
                {
                    yield return total + part;
                    total = part = 0;
                }
                part += value;
                isOpen = true;
            }
            else if (isOpen)
            {
                yield return total + part;
                total = part = 0;
                isOpen = false;
            }
        }
    }
}
