using System.Globalization;
using System.Text.RegularExpressions;

namespace Recipe_book.Ingredients;

/// <summary>Reads quantities written as digits, fractions (3/4, ¾), ranges (2-3) or Hebrew words (שתי, חצי, וחצי).</summary>
public static class Quantity
{
    static readonly Dictionary<string, double> Words = new()
    {
        ["חצי"] = .5, ["רבע"] = .25, ["שליש"] = 1 / 3.0, ["אחד"] = 1, ["אחת"] = 1,
        ["שני"] = 2, ["שתי"] = 2, ["שניים"] = 2, ["שתיים"] = 2, ["שתים"] = 2,
        ["שלוש"] = 3, ["שלושה"] = 3, ["שלושת"] = 3, ["ארבע"] = 4, ["ארבעה"] = 4, ["ארבעת"] = 4,
        ["חמש"] = 5, ["חמישה"] = 5, ["חמשת"] = 5, ["שש"] = 6, ["שישה"] = 6, ["ששת"] = 6,
        ["שבע"] = 7, ["שבעה"] = 7, ["שבעת"] = 7, ["שמונה"] = 8, ["שמונת"] = 8,
        ["תשע"] = 9, ["תשעה"] = 9, ["תשעת"] = 9, ["עשר"] = 10, ["עשרה"] = 10, ["עשרת"] = 10, ["תריסר"] = 12, ["מאה"] = 100, ["מאתיים"] = 200, ["קצת"] = 1, ["מעט"] = 1, ["כמה"] = 3,
    };

    const string VulgarChars = "¼½¾⅓⅔";
    static readonly double[] VulgarValues = { .25, .5, .75, 1 / 3.0, 2 / 3.0 };
    static readonly Regex Number = new(@"^(\d+(?:[.,]\d+)?)?(?:/(\d+))?([¼½¾⅓⅔])?$", RegexOptions.Compiled);

    /// <summary>Value of one word ("2", "1.5", "3/4", "½", "2-3", "שתי", "וחצי"), or null if it is not a quantity. A range gives its upper end.</summary>
    public static double? Parse(string word)
    {
        var parts = word.Split('-').Select(One).ToArray();
        return parts.All(p => p != null) ? parts.Max() : null;
    }

    static double? One(string word)
    {
        if (word.Length > 1 && word[0] == 'ו' && One(word[1..]) is double fraction && fraction < 1) return fraction; // וחצי
        if (Words.TryGetValue(word, out var known)) return known;

        var m = Number.Match(word);
        if (word.Length == 0 || !m.Success) return null;

        double value = m.Groups[1].Success ? double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) : 0;
        if (m.Groups[2].Success) value /= double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        if (m.Groups[3].Success) value += VulgarValues[VulgarChars.IndexOf(m.Groups[3].Value[0])];
        return value > 0 ? value : null;
    }

    /// <summary>Removes the leading quantity words and returns their sum ("2 וחצי" = 2.5).</summary>
    public static double Take(List<string> words) => TakeWhile(words, _ => true);

    /// <summary>Removes fractions joined with "ו" that follow a unit ("כוס וחצי").</summary>
    public static double TakeFractions(List<string> words) => TakeWhile(words, v => v < 1 && words[0][0] == 'ו');

    static double TakeWhile(List<string> words, Func<double, bool> accept)
    {
        double total = 0;
        while (words.Count > 0 && Parse(words[0]) is double v && accept(v))
        {
            total = words[0] == "תריסר" && total is > 0 and < 1 ? total * 12 : total + v; // "חצי תריסר" = 6
            words.RemoveAt(0);
        }
        return total;
    }
}
