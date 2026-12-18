using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Recipe_book.Ingredients;

public enum Kind { Unit, Product, Modifier, Alias }

/// <summary>One known spelling. `Surface` is a way to write `Lemma` (Plural = it is the plural spelling). An Alias maps a mistyped phrase to its fix.</summary>
public record Form(string Surface, string Lemma, Kind Kind, bool Plural = false);

/// <summary>
/// Everything the app knows about units and products. It ships with a trained seed (lexicon.json)
/// and keeps learning from what the user types and corrects (see <see cref="Learned"/>).
/// </summary>
public sealed class Lexicon
{
    // How a product is prepared or sized. Each stem (masculine singular) also stands for its feminine and plural forms. Never a trait that makes it another product (טחון, מתוקה, חריף).
    const string Modifiers = "קצוץ,מגורר,כתוש,גרוס,חתוך,קלוף,מקולף,סחוט,טרוף,מומס,מופשר,מרוכך,מנופה,שטוח,גדוש,חלק,שלם,מוכן,בשל,גדול,קטן,בינוני,בשרני,דק,גס,טרי,רותח,פושר,קר,חם";
    // "פרוס" is a modifier only in the plural: a sliced cheese or loaf (גבינה צהובה פרוסה, לחם פרוס) is a product of its own.
    const string Remarks = "אחד,אחת,מאוד,פרוסים,פרוסות,לקוביות,לרצועות,לפרוסות,לחצאים,לרבעים,לפלחים,לטבעות,לעיגולים,לחתיכות,לטיגון,למריחה,להגשה,לקישוט,לציפוי,לשימון,לפיזור,לתיבול,להברשה";

    public static Lexicon Current { get; set; } = Default();

    /// <summary>Raised whenever the user teaches the lexicon something, so it can be saved.</summary>
    public event Action<Form>? Learned;

    readonly Dictionary<(Kind, string), Form> _forms = new();
    readonly Dictionary<(Kind, string), Form> _plurals = new(); // (kind, lemma key) -> its plural spelling
    public IEnumerable<Form> Forms => _forms.Values;

    public static Lexicon Default()
    {
        var lex = new Lexicon();
        foreach (var row in Units.Seed)
        {
            var part = row.Split('|');
            lex.Add(new Form(part[1], part[0], Kind.Unit, true));
            foreach (var alias in part.ElementAtOrDefault(2)?.Split(',') ?? Array.Empty<string>()) lex.Add(new Form(alias, part[0], Kind.Unit));
            lex.Add(new Form(part[0], part[0], Kind.Unit));
        }
        foreach (var word in Modifiers.Split(',').SelectMany(Hebrew.Inflect).Concat(Remarks.Split(','))) lex.Add(new Form(word, word, Kind.Modifier));
        return lex;
    }

    public void Add(Form form)
    {
        _forms[(form.Kind, Hebrew.Key(form.Surface))] = form;
        if (form.Plural) _plurals[(form.Kind, Hebrew.Key(form.Lemma))] = form;
    }

    /// <summary>The exact spelling, or else a singular guess that is attested in the lexicon (then the spelling is a plural).</summary>
    public Form? Find(string surface, Kind kind)
    {
        var exact = Hebrew.Key(surface);
        foreach (var variant in Hebrew.Variants(surface))
        {
            if (!_forms.TryGetValue((kind, Hebrew.Key(variant)), out var form)) continue;
            return Hebrew.Key(variant) == exact ? form : form with { Surface = surface, Plural = Hebrew.IsPlural(surface, variant) };
        }
        return null;
    }

    public string Lemma(string surface, Kind kind) => Find(surface, kind)?.Lemma ?? surface.Trim();

    /// <summary>Canonical unit for a stored value; empty means "no unit".</summary>
    public string UnitLemma(string? unit) => string.IsNullOrWhiteSpace(unit) ? Units.None : Lemma(unit, Kind.Unit);

    /// <summary>"קצוץ", "קצוצות" or "וקצוצות": a word that only says how the product is prepared.</summary>
    public bool IsModifier(string word) => Find(word, Kind.Modifier) != null || (word.Length > 2 && word[0] == 'ו' && Find(word[1..], Kind.Modifier) != null);

    /// <summary>True when known products start with this word ("אבקת" -> "אבקת אפייה"), so it is not a unit.</summary>
    public bool HeadsProduct(string word) => _forms.Values.Any(f => f.Kind == Kind.Product && f.Surface.StartsWith(word + " "));

    public string? Plural(string lemma, Kind kind) => _plurals.GetValueOrDefault((kind, Hebrew.Key(lemma)))?.Surface;

    /// <summary>The name in the singular or the plural, whichever way it was stored. Unknown words are returned unchanged.</summary>
    public string Spell(string name, Kind kind, bool plural)
    {
        var found = Find(name, kind);
        var lemma = found?.Lemma ?? name;
        return plural ? Plural(lemma, kind) ?? (found?.Plural == true ? name : lemma) : lemma;
    }

    /// <summary>All spellings a product name can be matched by (its singular guesses plus its learned lemma).</summary>
    public HashSet<string> Keys(string name)
    {
        var keys = Hebrew.Variants(name).Select(Hebrew.Key).ToHashSet();
        keys.Add(Hebrew.Key(Lemma(name, Kind.Product)));
        return keys;
    }

    /// <summary>A learned correction for a mistyped phrase ("בחית קולה" -> "פחית קולה"), or the text itself.</summary>
    public string Rewrite(string text) => _forms.GetValueOrDefault((Kind.Alias, Hebrew.Key(text)))?.Lemma ?? text;

    /// <summary>Known units/products one edit away (two for longer words) from a word that is probably a typo, closest first.</summary>
    public IEnumerable<string> Suggest(string word, Kind kind)
    {
        var key = Hebrew.Key(word);
        int max = key.Length <= 4 ? 1 : 2;
        return _forms.Values.Where(f => f.Kind == kind)
                     .Select(f => (f.Lemma, Distance: Hebrew.Distance(key, Hebrew.Key(f.Surface))))
                     .Where(x => x.Distance > 0 && x.Distance <= max)
                     .OrderBy(x => x.Distance).ThenBy(x => x.Lemma).Select(x => x.Lemma).Distinct();
    }

    /// <summary>Remember what the user wrote or corrected: `surface` is a spelling of `lemma`.</summary>
    public void Learn(string surface, string lemma, Kind kind, bool plural = false)
    {
        var form = new Form(surface.Trim(), lemma.Trim(), kind, plural);
        Add(form);
        Learned?.Invoke(form);
    }

    /// <summary>Learn from a line the user just added: a new product, or a new (plural) spelling of a known one.</summary>
    public void Observe(Parsed line)
    {
        if (line.Name.Length == 0 || _forms.ContainsKey((Kind.Product, Hebrew.Key(line.NameSurface)))) return;
        Learn(line.NameSurface, line.Name, Kind.Product, plural: line.Known && Hebrew.IsPlural(line.NameSurface, line.Name));
    }

    /// <summary>Marks a word as the plural of another when one of its singular guesses is already known (units and products).</summary>
    public void LinkPlurals()
    {
        foreach (var form in _forms.Values.Where(f => f.Kind is Kind.Product or Kind.Unit && !f.Plural && f.Surface == f.Lemma).ToList())
        {
            var single = Hebrew.Variants(form.Surface).Skip(1).Where(v => Hebrew.IsPlural(form.Surface, v))
                               .Select(v => _forms.GetValueOrDefault((form.Kind, Hebrew.Key(v)))).FirstOrDefault(f => f != null);
            if (single != null && Hebrew.Key(single.Lemma) != Hebrew.Key(form.Lemma)) Add(form with { Lemma = single.Lemma, Plural = true });
        }
    }

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Lexicon Load(Stream stream)
    {
        var lex = Default();
        foreach (var form in JsonSerializer.Deserialize<List<Form>>(stream, Json)!) lex.Add(form);
        return lex;
    }

    /// <summary>Writes everything that is not already built in.</summary>
    public void Save(Stream stream)
    {
        var builtIn = Default()._forms;
        var learned = _forms.Where(p => !builtIn.ContainsKey(p.Key) || builtIn[p.Key] != p.Value).Select(p => p.Value).OrderBy(f => f.Kind).ThenBy(f => f.Lemma);
        JsonSerializer.Serialize(stream, learned, Json);
    }
}
