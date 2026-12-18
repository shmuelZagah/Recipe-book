namespace Recipe_book.Ingredients;

/// <summary>When the user fixes how an item is written, the fix is remembered and applied to every list.</summary>
public static class Corrections
{
    /// <summary>The way an item is written without its quantity: "פחית קולה".</summary>
    public static string Phrase(IShoppingLine item) =>
        string.IsNullOrWhiteSpace(item.Unit) || item.Unit == Units.None ? item.Name : $"{item.Unit} {item.Name}";

    /// <summary>Remembers the correction (the old phrase will be fixed automatically next time) and returns the fixed line.</summary>
    public static Parsed Teach(string oldPhrase, string newPhrase, Lexicon lex)
    {
        lex.Learn(oldPhrase, newPhrase, Kind.Alias);
        var fixedLine = IngredientParser.Parse(newPhrase, lex);
        lex.Observe(fixedLine);
        return fixedLine;
    }

    /// <summary>Rewrites every item written as <paramref name="oldPhrase"/> and merges the items that became equal. Returns how many were fixed and which were absorbed.</summary>
    public static (int Fixed, List<T> Removed) Apply<T>(IList<T> items, string oldPhrase, Parsed target, Lexicon lex) where T : IShoppingLine
    {
        var old = Hebrew.Key(oldPhrase);
        var hits = items.Where(i => Hebrew.Key(Phrase(i)) == old).ToList();
        foreach (var item in hits)
        {
            item.Name = target.StoredName;
            item.Unit = target.Unit == Units.None ? "" : target.Unit;
            item.CustomDisplay = null!;
            item.UpdateDisplayText();
        }
        return (hits.Count, ShoppingMerger.Merge(items, lex));
    }
}
