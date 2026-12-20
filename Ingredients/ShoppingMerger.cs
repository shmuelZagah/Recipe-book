namespace Recipe_book.Ingredients;

/// <summary>What a list item needs to expose so it can be merged and corrected. Implemented by the shopping-list item classes.</summary>
public interface IShoppingLine
{
    string Name { get; set; }
    double Quantity { get; set; }
    string Unit { get; set; }
    string Category { get; set; }
    string CustomDisplay { get; set; }
    string Note { get; set; }
    void UpdateDisplayText();
}

/// <summary>Adds lines to a list and merges lines that are the same product in the same unit family.</summary>
public static class ShoppingMerger
{
    record Signature(HashSet<string> Keys, string Family);

    static Signature Sign(string name, string? unit, Lexicon lex) => new(lex.Keys(name), Units.Family(lex.UnitLemma(unit)));

    static bool Same(Signature a, Signature b) => a.Family == b.Family && a.Keys.Overlaps(b.Keys);

    /// <summary>Adds a parsed line, merging it into the existing line of the same product (g and kg, plural and singular) when there is one.</summary>
    public static T Add<T>(IList<T> items, Parsed line, Lexicon lex, Func<T> create) where T : IShoppingLine
    {
        var sign = Sign(line.Name, line.Unit, lex);
        var target = items.FirstOrDefault(i => Same(Sign(i.Name, i.Unit, lex), sign));
        if (target == null)
        {
            target = create();
            target.Name = line.StoredName;
            target.Unit = line.Unit;
            items.Add(target);
        }
        Absorb(target, line.Quantity, line.Unit, line.StoredName, line.Note, lex);
        return target;
    }

    /// <summary>Merges every group of equal lines into its first line. Returns the lines that were absorbed (to delete from storage).</summary>
    public static List<T> Merge<T>(IList<T> items, Lexicon lex) where T : IShoppingLine
    {
        var kept = new List<(T Item, Signature Sign)>();
        var removed = new List<T>();
        foreach (var item in items)
        {
            var sign = Sign(item.Name, item.Unit, lex);
            int at = kept.FindIndex(k => Same(k.Sign, sign));
            if (at < 0) { kept.Add((item, sign)); continue; }

            Absorb(kept[at].Item, item.Quantity, item.Unit, item.Name, item.Note, lex);
            removed.Add(item);
        }
        foreach (var gone in removed) items.Remove(gone);
        return removed;
    }

    static void Absorb(IShoppingLine target, double quantity, string? unit, string name, string? note, Lexicon lex)
    {
        var (added, _) = Units.ToBase(quantity, lex.UnitLemma(unit));
        var (existing, family) = Units.ToBase(target.Quantity, lex.UnitLemma(target.Unit));
        (target.Quantity, var merged) = Units.Humanize(existing + added, family);

        target.Unit = merged == Units.None ? "" : merged;
        target.CustomDisplay = null!; // the text is rebuilt from the new quantity
        target.Note = JoinNotes(target.Note, note);
        LearnPluralPair(target.Name, name, lex);
        target.UpdateDisplayText();
    }

    /// <summary>One line of notes: the notes of merged lines are joined with a comma, without repeating one.</summary>
    static string JoinNotes(string? a, string? b) =>
        string.Join(", ", $"{a},{b}".Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).DistinctBy(Hebrew.Key));

    /// <summary>When two spellings differ only by plural ("עגבניות שרי" / "עגבנייה שרי"), remember which is the plural.</summary>
    static void LearnPluralPair(string a, string b, Lexicon lex)
    {
        if (Hebrew.Key(a) == Hebrew.Key(b)) return;
        if (Hebrew.Variants(a).Skip(1).Select(Hebrew.Key).Contains(Hebrew.Key(b)) && Hebrew.IsPlural(a, b)) lex.Learn(a, b, Kind.Product, plural: true);
        else if (Hebrew.Variants(b).Skip(1).Select(Hebrew.Key).Contains(Hebrew.Key(a)) && Hebrew.IsPlural(b, a)) lex.Learn(b, a, Kind.Product, plural: true);
    }
}
