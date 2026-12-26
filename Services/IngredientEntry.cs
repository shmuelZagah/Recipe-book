using Recipe_book.Helpers;
using Recipe_book.Ingredients;
using Recipe_book.Models.Recipes;

namespace Recipe_book.Services;

/// <summary>Turns a typed ingredient line into data. Shared by the shopping list and the recipe editor so both learn units the same way.</summary>
public static class IngredientEntry
{
    /// <summary>Parses a typed line. For an unfamiliar first word it asks whether it is a typo of a known unit or a new unit, and remembers the answer. Null when the line has no product.</summary>
    public static async Task<Parsed?> ParseAsync(string text)
    {
        var lexicon = Lexicon.Current;
        var line = IngredientParser.Parse(text, lexicon);
        if (string.IsNullOrWhiteSpace(line.Name)) return null;

        if (line.NewUnit is { } word)
        {
            var close = lexicon.Suggest(word, Kind.Unit).Take(4).ToList();
            if (close.Count > 0 && await Prompts.ChooseAsync($"'{word}' לא מוכרת כיחידה. למה התכוונת?", "זו יחידה חדשה", close) is { } guess)
            {
                lexicon.Learn($"{word} {line.NameSurface}", $"{guess} {line.NameSurface}", Kind.Alias); // next time it is fixed automatically
                line = IngredientParser.Parse(text.Replace(word, guess), lexicon);
            }
            else lexicon.Learn(word, word, Kind.Unit);
        }
        return line;
    }

    /// <summary>A recipe ingredient from a typed line, or null when it has no product. The typed text is kept so it can be shown and edited as typed.</summary>
    public static async Task<Ingredient?> CreateAsync(string text)
    {
        if (await ParseAsync(text) is not { } line) return null;
        Lexicon.Current.Observe(line);
        var ingredient = new Ingredient { RawText = text.Trim() };
        Apply(ingredient, line);
        return ingredient;
    }

    /// <summary>Re-reads the typed text of an edited ingredient, without asking anything.</summary>
    public static void Reparse(Ingredient ingredient)
    {
        if (string.IsNullOrWhiteSpace(ingredient.RawText)) return;
        var line = IngredientParser.Parse(ingredient.RawText, Lexicon.Current);
        if (!string.IsNullOrWhiteSpace(line.Name)) Apply(ingredient, line);
    }

    private static void Apply(Ingredient ingredient, Parsed line)
    {
        ingredient.Name = line.StoredName;
        ingredient.Quantity = line.Quantity;
        ingredient.Unit = line.Unit;
        ingredient.Note = line.Note;
    }
}
