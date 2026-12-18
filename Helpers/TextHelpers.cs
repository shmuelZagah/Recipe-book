using Recipe_book.Ingredients;

namespace Recipe_book.Helpers;

/// <summary>Thin wrappers kept for ShoppingListBuilderService. New code: use <see cref="Hebrew"/> and <see cref="IngredientParser"/> from the Ingredients folder.</summary>
public static class TextHelpers
{
    public static List<string> GetPossibleSingulars(string name) => Hebrew.Variants(name).ToList();

    public static int ComputeLevenshteinDistance(string s, string t) => Hebrew.Distance(s, t);
}
