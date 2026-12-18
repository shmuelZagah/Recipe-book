using System.Text.RegularExpressions;

namespace Recipe_book.Ingredients;

/// <summary>
/// One parsed line. <c>Name</c> is the known product's lemma (or the text as typed when unknown), <c>NameSurface</c> is what was typed.
/// <c>NewUnit</c> is set when the first word looks like a unit the lexicon has not seen: ask the user (see <see cref="Lexicon.Suggest"/>) before using it.
/// </summary>
public record Parsed(double Quantity, string Unit, string Name, string NameSurface, bool Known, string? NewUnit = null)
{
    /// <summary>How to store the name on a list item: with a unit the product keeps the way it was typed ("3 חבילות של עוגיות"), without one it is the lemma.</summary>
    public string StoredName => Unit == Units.None ? Name : NameSurface;
}

public static class IngredientParser
{
    // brackets, ", note", "/ alternative", "או alternative", "+ extra", trailing remarks ("בלי עור", egg size), "כ-" (about), percentages ("32-38%") and whatever bullet starts the line
    static readonly Regex Noise = new(@"\([^)]*\)|,\s.*$|\s(?:/|או|\+)\s.*$|(?<=\p{L})/.*$|\s*(?:לפי הטעם|לא חובה|אופציונלי)\s*$|\s(?:בלי|ללא)\s(?:עור|עצמות|גרעינים|זרעים|קליפה)\s*$|\s(?:XL|L|M|S)\s*$|\s\d+(?:[.,\-]\d+)*%|^(?:[^\p{L}\p{N}]+|כ[-\s]+(?=\d)|לפי הטעם\s+)", RegexOptions.Compiled);
    static readonly Regex Invisible = new(@"[\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]", RegexOptions.Compiled); // direction marks that come along when text is copied from a web page
    static readonly Regex Dashes = new(@"[־–—]", RegexOptions.Compiled); // maqaf and long dashes: "6־8"
    static readonly Regex ThreeQuarters = new(@"שלוש(?:ת|ה)? רבע(?:י|ים)?", RegexOptions.Compiled);

    static List<string> Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList(); // any white space, including the non-breaking one

    /// <summary>"שלוש חבילות של שוקולד" -> 3 חבילה שוקולד. Never changes the lexicon: learning is explicit (<see cref="Lexicon.Observe"/>).</summary>
    public static Parsed Parse(string line, Lexicon lex)
    {
        var (quantity, words) = Split(line, lex);
        words = Words(lex.Rewrite(string.Join(' ', words)));

        string unit = Units.None;
        string? newUnit = null;
        bool wholeIsProduct = lex.Find(string.Join(' ', words), Kind.Product) != null; // "אבקת אפייה" is a product, not "אבקת" + "אפייה"
        if (!wholeIsProduct && words.Count > 0 && lex.Find(words[0], Kind.Unit) is { } known)
        {
            unit = known.Lemma;
            words.RemoveAt(0);
            quantity = (quantity == 0 ? 1 : quantity) + Quantity.TakeFractions(words); // "כוס וחצי" = 1.5
        }
        else if (LooksLikeNewUnit(words, lex))
        {
            unit = newUnit = words[0];
            words.RemoveAt(0);
        }

        var (surface, product) = Product(words, lex);
        return new Parsed(quantity == 0 ? 1 : quantity, unit, product?.Lemma ?? surface, surface, product != null, newUnit);
    }

    /// <summary>A line split into its quantity and the words that follow it. Those words are what a remembered correction (an alias) is matched against.</summary>
    public static (double Quantity, List<string> Words) Split(string line, Lexicon lex)
    {
        var words = Words(Noise.Replace(ThreeQuarters.Replace(Dashes.Replace(Invisible.Replace(line, ""), "-"), "¾"), " "));
        double quantity = Quantity.Take(words);
        if (quantity == 0) { words = QuantityFirst(words, lex); quantity = Quantity.Take(words); }
        return (quantity, words);
    }

    /// <summary>The product a phrase names, without "של" and without modifiers ("בצל קצוץ דק" -> "בצל") unless the whole phrase is a known product. Product is null when unknown.</summary>
    public static (string Surface, Form? Product) Product(IEnumerable<string> phrase, Lexicon lex)
    {
        var words = phrase.Where(w => w != "של").ToList();
        while (words.Count > 1 && lex.Find(string.Join(' ', words), Kind.Product) == null)
        {
            if (lex.IsModifier(words[^1])) words.RemoveAt(words.Count - 1);
            else if (lex.IsModifier(words[0])) words.RemoveAt(0);
            else break;
        }
        var surface = string.Join(' ', words);
        return (surface, lex.Find(surface, Kind.Product));
    }

    /// <summary>"תפוחי אדמה 2 ק״ג", "סוכריות קילו וחצי", "בננות קילו", "ביצים 3" -> the quantity phrase at the end moves to the front. It needs a number, a fraction or a weight/volume unit, so "גבינה צהובה פרוסה" stays as it is.</summary>
    static List<string> QuantityFirst(List<string> words, Lexicon lex)
    {
        for (int tail = Math.Min(3, words.Count - 1); tail >= 1; tail--)
        {
            var moved = words[^tail..].Concat(words[..^tail]).ToList();
            var rest = moved.ToList();
            double amount = Quantity.Take(rest);
            if (rest.Count > 0 && lex.Find(rest[0], Kind.Unit) is { } unit)
            {
                rest.RemoveAt(0);
                amount += Quantity.TakeFractions(rest);
                if (amount == 0 && Units.IsMeasure(unit.Lemma)) amount = 1; // "בננות קילו": a bare measure means one of it
            }
            if (amount > 0 && rest.Count == words.Count - tail) return moved;
        }
        return words;
    }

    /// <summary>An unknown first word that counts the rest is most likely a unit: it is followed by a known product ("2 גביע שמנת") or by an explicit "של" ("חפיסות של סוכריות").</summary>
    static bool LooksLikeNewUnit(List<string> words, Lexicon lex)
    {
        if (words.Count < 2
            || lex.Find(string.Join(' ', words), Kind.Product) != null
            || lex.Find(words[0], Kind.Product) != null
            || lex.HeadsProduct(words[0])) return false;
        return words[1] == "של" ? words.Count > 2 : lex.Find(string.Join(' ', words.Skip(1)), Kind.Product) != null;
    }
}
