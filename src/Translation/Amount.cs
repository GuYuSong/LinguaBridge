using System.Globalization;
using System.Text.RegularExpressions;

namespace LinguaBridge;

/// <summary>
/// Numbers with a scale, such as "3.5亿" and "2 billion". Chinese, Japanese and Korean count in steps of ten thousand, and most
/// other languages in steps of a thousand. A model that sees the scale without its digits often takes the wrong one, so that
/// "3.5亿" becomes "3.5 billion". These numbers are therefore written anew here, and the model only sees a token.
/// </summary>
internal static partial class Amount
{
    const string Digits = @"[0-9０-９]{1,15}(?:,[0-9]{3})*(?:\.[0-9０-９]+)?", Sign = "[百千万萬亿億백천만억]", Currency = "[$€£¥￥]";
    const string To = @"\s*(?:[-~～–—]|到|至)\s*";

    /// <summary>
    /// What only begins with such a sign: a holiday, "in case", "by all means", percentage points, and units such as "千米".
    /// "8080千万别改" is about the number 8080, while "3万一个月" are 30,000 a month.
    /// </summary>
    const string OtherWord = "万圣|万一(?![个台年月天次套份只条张位人平晚小斤件辆股单座块部把头亩米百千两])|千万(?=要|得|别|勿|莫|可别|不[要能可得准许用]|记得|注意|小心|当心)"
        + "|百分(?!钟)|千[米克瓦卡赫帕焦伏]|千字节";

    /// <summary>"3.5亿", "3千万", "20多万" or "3百多万".</summary>
    const string InSigns = Digits + @"\s*(?>(?:(?<more>[多余])?(?!" + OtherWord + ")" + Sign + "){1,4})";

    /// <summary>A number behind an amount that has nothing to do with it: "2万1个月" are 20,000 for one month.</summary>
    const string Separate = @"1\s*(?:个(?:月|小时|人)|小时|[天年月周次台套份人])|(?:19|20)[0-9]{2}\s*年";

    /// <summary>One or several of them, as in "1万2千", "10万零5百", "3만 5천" and "12万3456". "1万2" is short for the first one.</summary>
    const string Sum = "(?>" + InSigns + "(?:(?:零|(?<=[백천만억])\\s)?" + InSigns + ")*)"
        + "(?:零?(?!" + Separate + ")[0-9]{1,4}(?![0-9０-９A-Za-z_%十百千万萬亿億]|[.,][0-9])|(?![0-9０-９])|(?=" + Separate + "))";

    /// <summary>"3成" and "3割" are 30 percent, but "3成功" is about something that has succeeded.</summary>
    const string InTenths = @"(?<tenths>[0-9０-９](?:\.[0-9０-９])?)\s*(?:割(?![りるれらっ合])|成(?![0-9０-９功为立长果分人熟绩语]|员(?!工)|本(?![地来身])|品(?!牌)|效(?![率果])|交(?![易互通流])|像(?!素)|型(?!号)))";

    /// <summary>"300多个" are more than 300, which is hard to translate without the number. Only a round number can be meant like that.</summary>
    const string WithMore = @"(?:[1-9][0-9]?0+|[1-9][0-9]{0,2},[0-9]{3})(?=\s*[多余][个条次行人种张份台只件页秒分天年月周倍米元块])";

    /// <summary>"百分之30", "3分之2" and "万分之5" name the parts of a fraction in the opposite order.</summary>
    const string Fraction = "(?<![零〇一二两兩三四五六七八九十百千万萬亿億])(?:百分之\\s*(?:(?<from>" + Digits + ")" + To + ")?(?<percent>" + Digits + ")"
        + "|(?<whole>" + Digits + @"(?:\s*" + Sign + @")*|[十百千万萬亿億]+)\s*分之\s*(?<part>" + Digits + "))";

    /// <summary>"2.5 million".</summary>
    const string InWords = Digits + @"[\s\-]*(?<word>(?i:thousand|million|billion|trillion))s?\b";

    /// <summary>
    /// All of them, also "3到5万" and "3 to 5 billion". It is a part of <see cref="TextPatterns.Protected"/> as well. The group "next"
    /// tells that another number or a name follows directly, from which only the sign of the scale has separated this one.
    /// </summary>
    internal const string Pattern = "(?<![A-Za-z0-9_.,])(?<currency>" + Currency + ")?(?:(?<amount>" + Fraction + ")"
        + "|(?:(?<from>" + Digits + ")" + To + ")?(?<amount>" + Sum + "|" + InTenths + "|" + WithMore + @")(?:\s*(?<more>多(?![的少久大长高远快])|余(?![额下地量数])))?"
        + "|(?:(?<from>" + Digits + @")\s*(?:[-–—]|to|or|(?<=\b[Bb]etween\s+" + Currency + @"?[0-9.,]+\s+)and)\s*" + Currency + "?)?(?<amount>" + InWords + "))(?:(?<next>(?=[A-Za-z0-9０-９]))|)";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex Any { get; }

    [GeneratedRegex("零?(?<digits>" + Digits + @")(?:\s*(?:[多余]?(?<sign>" + Sign + @"))+|[\s\-]*(?<word>[A-Za-z]+))?", RegexOptions.CultureInvariant, TextPatterns.Timeout)]
    private static partial Regex Part { get; }

    /// <summary>The same number in the way the other language writes it, or null if it can stay as it is.</summary>
    /// <param name="match">A match of <see cref="Pattern"/>.</param>
    /// <param name="target">The language of the translation.</param>
    internal static string? Rewrite(Match match, Language target)
    {
        var from = match.Groups["from"];
        try
        {
            if (match.Groups["percent"] is { Success: true } percent) return InPercent(percent, 1);
            if (match.Groups["tenths"] is { Success: true } tenths) return InPercent(tenths, 10);
            if (match.Groups["part"] is { Success: true } part)
                return WholeOf(match.Groups["whole"].Value) is { } whole ? Plain(Parse(part.Value)) + "/" + Write(whole, target) : null;

            var amount = match.Groups["amount"].Value;
            if (match.Groups["word"].Success != target.CountsInMyriads || ValueOf(amount) is not { } value) return null;
            var result = Write(value, target);
            if (from.Success)
            {
                var first = Part.Match(amount);
                var (least, most) = (Parse(from.Value), Parse(first.Groups["digits"].Value));
                // "3到5万" leaves out the scale of the first number, while "1到100万" really begins at one.
                if (least > 0 && least < most && most / least < 10) least *= ScaleOf(first);
                result = Write(least, target) + "-" + result;
            }
            return match.Groups["currency"].Value + result + (match.Groups["more"].Success ? "+" : "");
        }
        catch (OverflowException) { return null; }

        string InPercent(Group share, int factor) =>
            (from.Success ? Plain(Parse(from.Value) * factor) + "%-" : "") + Plain(Parse(share.Value) * factor) + "%";
    }

    /// <summary>Takes these numbers out of a text and adds their values to the list. The digits of a fraction stay there.</summary>
    internal static string TakeFrom(string text, List<decimal> values) => Any.Replace(text, match =>
    {
        if (match.Groups["percent"].Success || match.Groups["part"].Success) return match.Value;
        try
        {
            var value = match.Groups["tenths"] is { Success: true } tenths ? Parse(tenths.Value) * 10 : ValueOf(match.Groups["amount"].Value);
            if (value == null) return match.Value;
            values.Add(value.Value);
        }
        catch (OverflowException) { return match.Value; }
        return match.Groups["from"].Value + " ";
    });

    /// <summary>The value of "1万2千", "1万2" or "2.5 million". Null if the parts do not belong together, as in "1万2万3万".</summary>
    static decimal? ValueOf(string amount)
    {
        decimal total = 0, last = decimal.MaxValue;
        foreach (Match part in Part.Matches(amount))
        {
            var scale = ScaleOf(part);
            // A single digit at the end counts in the next lower unit. "1万零2" names it differently.
            if (scale == 1 && total > 0 && part.Length == 1) scale = last / 10;
            var value = Parse(part.Groups["digits"].Value) * scale;
            if (value >= last) return null;
            (total, last) = (total + value, scale);
        }
        return total;
    }

    /// <summary>The "80万" of "80万分之1", or the "万" of "万分之5".</summary>
    static decimal? WholeOf(string text) => char.IsDigit(text[0]) ? ValueOf(text) : text.Aggregate(1m, (product, sign) => product * ScaleOf(sign));

    /// <param name="part">A match of <see cref="Part"/>.</param>
    static decimal ScaleOf(Match part) => part.Groups["word"] is { Success: true } word ? ScaleOf(word.Value)
        : part.Groups["sign"].Captures.Aggregate(1m, (product, sign) => product * ScaleOf(sign.Value[0]));

    static decimal ScaleOf(string word) => word.ToLowerInvariant().TrimEnd('s') switch
    {
        "thousand" => 1_000m,
        "million" => 1_000_000m,
        "billion" => 1_000_000_000m,
        _ => 1_000_000_000_000m
    };

    internal static decimal ScaleOf(char sign) => sign switch
    {
        '十' => 10m,
        '百' or '백' => 100m,
        '千' or '천' => 1_000m,
        '万' or '萬' or '만' => 10_000m,
        _ => 100_000_000m
    };

    /// <summary>Digits can be wide ones, and can have commas between their groups.</summary>
    internal static decimal Parse(string digits) => decimal.Parse(
        string.Concat(digits.Where(sign => sign != ',').Select(sign => char.IsDigit(sign) ? (char)('0' + (int)char.GetNumericValue(sign)) : sign)),
        CultureInfo.InvariantCulture);

    static string Write(decimal value, Language language)
    {
        if (!language.CountsInMyriads) return value.ToString("#,0.############", CultureInfo.InvariantCulture);
        var (tenThousand, hundredMillion) = language.Code switch { "zh" => ('万', '亿'), "ja" => ('万', '億'), "ko" => ('만', '억'), _ => ('萬', '億') };
        return value >= 100_000_000m ? Write(value / 100_000_000m, language) + hundredMillion
            : value >= 10_000m ? Plain(value / 10_000m) + tenThousand
            : Plain(value);
    }

    /// <summary>The one way to write a number that others are compared with.</summary>
    internal static string Plain(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);
}
