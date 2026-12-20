namespace Recipe_book.Ingredients;

/// <summary>Writes a list item the way a person would: "2 פחיות של קולה", "3 ביצים", "1.5 כוסות קמח". A quantity of exactly one is left out.</summary>
public static class Formatter
{
    public static string Format(double quantity, string? unit, string name, Lexicon lex)
    {
        bool many = quantity > 1;
        string amount = quantity == 1 ? "" : quantity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        if (string.IsNullOrWhiteSpace(unit) || unit == Units.None) return Join(amount, lex.Spell(name, Kind.Product, many));

        var lemma = lex.UnitLemma(unit);
        var written = lex.Spell(lemma, Kind.Unit, many);
        return Units.IsMeasure(lemma) || Units.IsPart(lemma) ? Join(amount, written, name) : Join(amount, written, "של", name);
    }

    static string Join(params string[] parts) => string.Join(' ', parts.Where(p => p != ""));
}
