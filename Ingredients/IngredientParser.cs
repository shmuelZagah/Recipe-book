using System.Text.RegularExpressions;

namespace Recipe_book.Ingredients;

/// <summary>
/// One parsed line. <c>Name</c> is the known product's lemma (or the text as typed when unknown), <c>NameSurface</c> is what was typed.
/// <c>NewUnit</c> is set when the first word looks like a unit the lexicon has not seen: ask the user (see <see cref="Lexicon.Suggest"/>) before using it.
/// <c>Note</c> is free text the parser only sets aside (brackets, percentages, sizes, what is inside a pack); it never tries to understand it.
/// </summary>
public record Parsed(double Quantity, string Unit, string Name, string NameSurface, bool Known, string? NewUnit = null, string Note = "")
{
    /// <summary>How to store the name on a list item: with a unit the product keeps the way it was typed ("3 חבילות של עוגיות"), without one it is the lemma.</summary>
    public string StoredName => Unit == Units.None ? Name : NameSurface;
}

public static class IngredientParser
{
    // Parts that become the note: brackets, ", note", "/ alternative", "או alternative", "+ extra", trailing remarks ("בלי עור", egg size) and percentages ("32-38%")
    static readonly Regex NoteParts = new(@"\([^)]*\)|,\s.*$|\s(?:/|או|\+)\s.*$|(?<=\p{L})/.*$|\s*(?:לפי הטעם|לא חובה|אופציונלי)\s*$|\s(?:בלי|ללא)\s(?:עור|עצמות|גרעינים|זרעים|קליפה)\s*$|\s(?:XL|L|M|S)\s*$|\s\d+(?:[.,\-]\d+)*%", RegexOptions.Compiled);
    static readonly Regex Prefix = new(@"^(?:[^\p{L}\p{N}]+|כ[-\s]+(?=\d)|לפי הטעם\s+)", RegexOptions.Compiled); // whatever bullet starts the line, "כ-" (about)
    static readonly Regex Trailing = new(@"[\s.!;:]+$", RegexOptions.Compiled);
    static readonly Regex PercentWords = new(@"(\S+)\s+אחוז(?:ים)?", RegexOptions.Compiled); // "חמש אחוז" -> "5%"
    static readonly Regex Invisible = new(@"[\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]", RegexOptions.Compiled); // direction marks that come along when text is copied from a web page
    static readonly Regex Dashes = new(@"[־–—]", RegexOptions.Compiled); // maqaf and long dashes: "6־8"
    static readonly Regex ThreeQuarters = new(@"שלוש(?:ת|ה)? רבע(?:י|ים)?", RegexOptions.Compiled);

    static List<string> Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList(); // any white space, including the non-breaking one

    /// <summary>"שלוש חבילות של שוקולד" -> 3 חבילה שוקולד. Never changes the lexicon: learning is explicit (<see cref="Lexicon.Observe"/>).</summary>
    public static Parsed Parse(string line, Lexicon lex)
    {
        var (quantity, words, note) = SplitWithNote(line, lex);
        words = Words(lex.Rewrite(string.Join(' ', words)));

        string unit = Units.None;
        string? newUnit = null;
        bool wholeIsProduct = lex.Find(string.Join(' ', words), Kind.Product) != null; // "אבקת אפייה" is a product, not "אבקת" + "אפייה"
        if (!wholeIsProduct && words.Count > 0 && lex.Find(words[0], Kind.Unit) is { } known)
        {
            unit = known.Lemma;
            words.RemoveAt(0);
            if (quantity == 0) quantity = TakeCountBeforeOf(words);
            quantity = (quantity == 0 ? 1 : quantity) + Quantity.TakeFractions(words); // "כוס וחצי" = 1.5
        }
        else if (LooksLikeNewUnit(words, lex))
        {
            unit = newUnit = words[0];
            words.RemoveAt(0);
        }

        note = TakeRemarks(words, lex, note);
        var (surface, product) = Product(words, lex);
        return new Parsed(quantity == 0 ? 1 : quantity, unit, product?.Lemma ?? surface, surface, product != null, newUnit, note);
    }

    /// <summary>A line split into its quantity and the words that follow it. Those words are what a remembered correction (an alias) is matched against.</summary>
    public static (double Quantity, List<string> Words) Split(string line, Lexicon lex)
    {
        var (quantity, words, _) = SplitWithNote(line, lex);
        return (quantity, words);
    }

    static (double Quantity, List<string> Words, string Note) SplitWithNote(string line, Lexicon lex)
    {
        var notes = new List<string>();
        var text = Dashes.Replace(Invisible.Replace(line, ""), "-");
        text = PercentWords.Replace(text, m => Quantity.Parse(m.Groups[1].Value) is double n ? $"{n:0.##}%" : m.Value);
        text = Prefix.Replace(Trailing.Replace(ThreeQuarters.Replace(text, "¾"), ""), "");
        text = NoteParts.Replace(text, m => { notes.Add(m.Value.Trim(' ', ',', '(', ')', '/')); return " "; });

        var words = Words(text);
        double quantity = Quantity.Take(words);
        TakePackSize(words, lex, notes);
        if (quantity == 0) { words = QuantityFirst(words, lex); quantity = Quantity.Take(words); }
        return (quantity, words, string.Join(", ", notes.Where(n => n.Length > 0)));
    }

    /// <summary>
    /// What is inside a container is a note, not a quantity: "נייר טואלט חבילה של 30" -> חבילה נייר טואלט + "30",
    /// "מארז טונה של 4 קופסאות", "חבילת לחמניות 6 יחידות" and "שישייה קולה ליטר וחצי" keep the container and set the rest aside.
    /// </summary>
    static void TakePackSize(List<string> words, Lexicon lex, List<string> notes)
    {
        int of = words.IndexOf("של");
        if (of == 1 && words.Count > 3 && IsContainer(words[0], lex) && Quantity.Parse(words[2]) != null && lex.Find(words[3], Kind.Unit) != null)
        {
            notes.Add($"{words[2]} {words[3]}"); // "מארז של 4 חבילות שוקולד": what the pack holds comes right after "של"
            words.RemoveRange(1, 3);
            return;
        }
        if (of > 1 && of + 1 < words.Count && IsContainer(words[of - 1], lex) && Quantity.Parse(words[of + 1]) != null)
        {
            var container = words[of - 1];
            notes.Add(PackNote(words.Skip(of + 1)));
            words.RemoveRange(of - 1, words.Count - (of - 1));
            words.Insert(0, container);
            return;
        }

        if (words.Count < 3 || !IsContainer(words[0], lex)) return;
        for (int tail = Math.Min(3, words.Count - 2); tail >= 1; tail--)
        {
            var phrase = words[^tail..];
            if (!IsPackSize(phrase, lex)) continue;
            notes.Add(PackNote(phrase.SkipWhile(w => w == "של")));
            words.RemoveRange(words.Count - tail, tail);
            return;
        }
    }

    /// <summary>A bare count says what it counts: "30" -> "30 יחידות".</summary>
    static string PackNote(IEnumerable<string> phrase)
    {
        var text = string.Join(' ', phrase);
        return Quantity.Parse(text) != null ? $"{text} יחידות" : text;
    }

    static bool IsContainer(string word, Lexicon lex) =>
        lex.Find(word, Kind.Unit) is { } unit && unit.Lemma != Units.None && !Units.IsMeasure(unit.Lemma) && !Units.IsPart(unit.Lemma);

    /// <summary>"של 4 קופסאות", "6 יחידות", "ליטר וחצי", "1.5 ליטר", "ליטר": how much a container holds.</summary>
    static bool IsPackSize(List<string> phrase, Lexicon lex)
    {
        if (phrase[0] == "של") return phrase.Count > 1 && Quantity.Parse(phrase[1]) != null;
        var rest = phrase.ToList();
        bool hasNumber = Quantity.Take(rest) > 0;
        if (rest.Count > 0 && lex.Find(rest[0], Kind.Unit) is { } unit && Units.IsMeasure(unit.Lemma))
        {
            rest.RemoveAt(0);
            Quantity.TakeFractions(rest);
            return rest.Count == 0;
        }
        return hasNumber && rest.Count == 1; // a number and the thing it counts
    }

    static readonly HashSet<string> RemarkMarkers = new() { "לא", "שלא", "בלי", "ללא", "עם" };

    /// <summary>"בננות בשלות צהובות לא ירוק" -> בננות + note "בשלות צהובות לא ירוק": what follows a known product is a remark when it is long or negated. Plain modifiers ("בצל קצוץ") stay with <see cref="Product"/>.</summary>
    static string TakeRemarks(List<string> words, Lexicon lex, string note)
    {
        for (int len = Math.Min(3, words.Count - 1); len >= 1; len--)
        {
            if (lex.Find(string.Join(' ', words.Take(len)), Kind.Product) == null) continue;
            var rest = words.Skip(len).ToList();
            bool remark = rest[0] != "של" && (rest.Any(RemarkMarkers.Contains) || (rest.Count >= 2 && !rest.All(lex.IsModifier)));
            if (!remark) return note;
            words.RemoveRange(len, rest.Count);
            return string.Join(", ", new[] { note, string.Join(' ', rest) }.Where(n => n != ""));
        }
        return note;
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

    /// <summary>"קופסת שימורים אחת של עגבניות": a count word right before "של" is the quantity (digits are read elsewhere).</summary>
    static double TakeCountBeforeOf(List<string> words)
    {
        int i = words.IndexOf("של") - 1;
        if (i < 0 || char.IsDigit(words[i][0]) || Quantity.Parse(words[i]) is not double count) return 0;
        words.RemoveAt(i);
        return count;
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
            if (UnitThenNumber(words, tail, lex) is { } swapped) return swapped;
        }
        return words;
    }

    /// <summary>"שמן קנולה ליטר 1": a unit followed by its number at the end of the line, returned in the usual order ("1 ליטר שמן קנולה"). Null when the last words are not like that.</summary>
    static List<string>? UnitThenNumber(List<string> words, int tail, Lexicon lex)
    {
        var phrase = words[^tail..];
        var number = phrase.Skip(1).ToList();
        if (lex.Find(phrase[0], Kind.Unit) == null || Quantity.Take(number) == 0 || number.Count > 0) return null;
        return phrase.Skip(1).Append(phrase[0]).Concat(words[..^tail]).ToList();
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
