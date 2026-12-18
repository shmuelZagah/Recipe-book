namespace Recipe_book.Ingredients;

/// <summary>Writes a list item the way a person would: "2 פחיות של קולה", "3 ביצים", "1.5 כוסות קמח".</summary>
public static class Formatter
{
    public static string Format(double quantity, string? unit, string name, Lexicon lex)
    {
        bool many = quantity > 1;
        string amount = quantity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        if (string.IsNullOrWhiteSpace(unit) || unit == Units.None) return $"{amount} {lex.Spell(name, Kind.Product, many)}";

        var lemma = lex.UnitLemma(unit);
        var written = lex.Spell(lemma, Kind.Unit, many);
        return Units.IsMeasure(lemma) ? $"{amount} {written} {name}" : $"{amount} {written} של {name}";
    }
}
