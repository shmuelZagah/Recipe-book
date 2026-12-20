using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Recipe_book.Helpers;

namespace Recipe_book.Ingredients;

/// <summary>
/// The shipped product list (ingredients.json): the category and the conversions of every product the app knows from the start.
/// The Lab reads and edits it through this class, so the validation lives in one place. The app still seeds its database from the same file.
/// </summary>
public sealed class ProductCatalog
{
    /// <summary>BaseUnit is what the product is counted in: גרם, מ״ל or יחידות. AmountPerCup is how many of it fit in a cup (0 when unknown).</summary>
    public record Entry(string Keyword, string BaseUnit, double AmountPerCup, string Category);

    public static readonly string[] BaseUnits = { "גרם", "מ״ל", "יחידות" };

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNameCaseInsensitive = true };

    readonly string _path;
    readonly List<Entry> _entries;

    ProductCatalog(string path, List<Entry> entries) => (_path, _entries) = (path, entries);

    public IReadOnlyList<Entry> Entries => _entries;

    public static ProductCatalog Load(string path) =>
        new(path, JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path, Encoding.UTF8), Json) ?? new());

    /// <summary>The entry of a product, found the way the app finds it (letters that differ only in their final form are the same).</summary>
    public Entry? Find(string name) => _entries.FirstOrDefault(e => Hebrew.Key(e.Keyword) == Hebrew.Key(name));

    /// <summary>Adds the product or replaces its entry, and saves. Returns an error text, or null when it was saved.</summary>
    public string? Upsert(Entry entry)
    {
        entry = entry with { Keyword = entry.Keyword.Trim() };
        if (entry.Keyword.Length == 0) return "חסר שם מוצר";
        if (!AppConstants.ShoppingCategories.Contains(entry.Category)) return $"הקטגוריה '{entry.Category}' לא קיימת";
        if (!BaseUnits.Contains(entry.BaseUnit)) return $"יחידת הבסיס חייבת להיות אחת מ: {string.Join(", ", BaseUnits)}";
        if (entry.AmountPerCup < 0) return "הכמות בכוס לא יכולה להיות שלילית";

        int at = _entries.FindIndex(e => Hebrew.Key(e.Keyword) == Hebrew.Key(entry.Keyword));
        if (at < 0) _entries.Add(entry); else _entries[at] = entry;
        Save();
        return null;
    }

    public bool Remove(string keyword)
    {
        bool removed = _entries.RemoveAll(e => Hebrew.Key(e.Keyword) == Hebrew.Key(keyword)) > 0;
        if (removed) Save();
        return removed;
    }

    /// <summary>The file keeps its byte order mark, as the app's copy has always had.</summary>
    void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(_entries, Json), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
}
