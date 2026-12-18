using System.Text;

namespace Recipe_book.Ingredients;

/// <summary>Hebrew text helpers: spelling-insensitive keys, liberal singular guesses, edit distance.</summary>
public static class Hebrew
{
    const string Quotes = "\"'״׳”“`";
    static readonly Dictionary<char, char> Finals = new() { ['ך'] = 'כ', ['ם'] = 'מ', ['ן'] = 'נ', ['ף'] = 'פ', ['ץ'] = 'צ' };
    static readonly Dictionary<char, char> ToFinal = Finals.ToDictionary(p => p.Value, p => p.Key);

    /// <summary>Key for comparing spellings: ignores niqqud, quotes, final letters, doubled yod/vav, case and extra spaces.</summary>
    public static string Key(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var raw in text)
        {
            if (Quotes.Contains(raw) || (raw >= '֑' && raw <= 'ׇ')) continue;
            var c = char.IsWhiteSpace(raw) ? ' ' : char.ToLowerInvariant(Finals.GetValueOrDefault(raw, raw));
            if (c == ' ' && (sb.Length == 0 || sb[^1] == ' ')) continue;
            if ((c == 'י' || c == 'ו') && sb.Length > 0 && sb[^1] == c) continue;
            sb.Append(c);
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>A masculine singular adjective with its feminine and plural forms: קצוץ, קצוצה, קצוצים, קצוצות (בינוני: גם בינונית, טרי: טריה).</summary>
    public static IEnumerable<string> Inflect(string masculine)
    {
        var stem = Key(masculine); // Key swaps final letters for the regular ones, so a suffix can be added (חתוך -> חתוכה)
        yield return stem;
        yield return stem + "ה";
        if (stem.EndsWith('י')) yield return stem + "ת";
        yield return stem + "ים";
        yield return stem + "ות";
    }

    /// <summary>Liberal singular guesses for one word. A guess is only trusted when it is attested somewhere else.</summary>
    public static IEnumerable<string> Singulars(string word)
    {
        yield return word;

        if (word.Length > 3 && (word.EndsWith("ים") || word.EndsWith("ות")))
        {
            var stem = word[..^2];
            yield return stem;
            yield return stem + "ה";
            if (word.EndsWith("ות")) yield return stem + "יה";
            else if (ToFinal.TryGetValue(stem[^1], out var final)) yield return stem[..^1] + final;
        }
        if (word.Length >= 3 && word.EndsWith('י')) yield return word[..^1]; // construct plural: תפוחי אדמה -> תפוח אדמה
        if (word.Length >= 4 && word.EndsWith('ת') && !word.EndsWith("ות")) yield return word[..^1] + "ה"; // construct singular: חפיסת -> חפיסה
    }

    /// <summary>True when `surface` differs from its singular guess by a plural ending (ים, ות, construct י). A construct singular (חפיסת) is not a plural.</summary>
    public static bool IsPlural(string surface, string singular) =>
        surface.Split(' ').Zip(singular.Split(' ')).Any(p => Key(p.First) != Key(p.Second) && (p.First.EndsWith("ים") || p.First.EndsWith("ות") || p.First.EndsWith('י')));

    /// <summary>Every spelling a phrase could have in the singular (each of its first three words singularised). The phrase itself comes first.</summary>
    public static IEnumerable<string> Variants(string phrase) =>
        phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries)
              .Select((w, i) => i < 3 ? Singulars(w).ToArray() : new[] { w })
              .Aggregate(Enumerable.Repeat("", 1), (acc, options) => acc.SelectMany(a => options.Select(o => (a + " " + o).Trim())));

    /// <summary>Levenshtein edit distance.</summary>
    public static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Length];
    }
}
