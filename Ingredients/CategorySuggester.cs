namespace Recipe_book.Ingredients;

/// <summary>Guesses the category of a product nobody has classified yet, from the products that already have one.</summary>
public static class CategorySuggester
{
    /// <summary>
    /// The most likely categories, best first. A product scores for every known product it shares a word with, and the first word counts double
    /// because it names the thing in Hebrew ("גבינת עיזים" is a kind of גבינה).
    /// </summary>
    public static List<string> Suggest(string name, IEnumerable<(string Keyword, string Category)> known, int max = 3)
    {
        var words = Words(name);
        var scores = new Dictionary<string, int>();
        foreach (var (keyword, category) in known)
        {
            if (string.IsNullOrWhiteSpace(category) || category == "כללי") continue;
            var other = Words(keyword);
            int score = 0;
            for (int i = 0; i < words.Length; i++)
                if (other.Any(w => Related(w, words[i]))) score += i == 0 ? 2 : 1;
            if (score > 0) scores[category] = scores.GetValueOrDefault(category) + score;
        }
        int best = scores.Values.DefaultIfEmpty().Max();
        return scores.Where(p => p.Value * 2 >= best).OrderByDescending(p => p.Value).Take(max).Select(p => p.Key).ToList(); // weak guesses next to a strong one are only noise
    }

    static readonly System.Text.RegularExpressions.Regex Frozen = new(@"(?:^|\s)(?:קפוא|קפואה|קפואים|קפואות|מוקפא|מוקפאים)(?:\s|$)");

    /// <summary>A category that needs no question: "חומוס קפוא" is always a frozen product. Null when it is not obvious.</summary>
    public static string? Obvious(string name) => Frozen.IsMatch(name) ? "קפואים" : null;

    static string[] Words(string text) => Hebrew.Key(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The same word, or the same stem with another ending ("גבינת" ~ "גבינה", "חיתולים" ~ "חיתול").</summary>
    static bool Related(string a, string b) =>
        a == b || (Math.Min(a.Length, b.Length) >= 4 && (a[..^1] == b[..^1] || a[..^1] == b || b[..^1] == a));
}
