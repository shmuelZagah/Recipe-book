namespace Recipe_book.Helpers;

/// <summary>
/// Contains global constants used across the application.
/// </summary>
public static class AppConstants
{
    // A single source of truth for all shopping categories, in the order of a walk through the supermarket
    public static readonly string[] ShoppingCategories =
    {
        "ירקות ופירות", "לחם ומאפים", "חלב וביצים", "בשר, עוף ודגים", "שימורים ורטבים", "פסטה, אורז, קטניות ודגנים",
        "אפייה, תבלינים וסוכר", "חטיפים, אגוזים ופירות יבשים", "שמנים וממרחים", "משקאות", "קפואים", "ניקיון והיגיינה", "כללי"
    };

    /// <summary>Position of a category in the walk through the store; unknown names go last.</summary>
    public static int CategoryRank(string category)
    {
        int index = Array.IndexOf(ShoppingCategories, category);
        return index < 0 ? ShoppingCategories.Length : index;
    }

    /// <summary>The categories the app used before the supermarket-order list, and what each became. Applied once to saved data.</summary>
    public static readonly Dictionary<string, string> LegacyCategories = new()
    {
        ["בשרים ודגים"] = "בשר, עוף ודגים", ["מוצרי אפייה בסיסיים"] = "אפייה, תבלינים וסוכר", ["קטניות"] = "פסטה, אורז, קטניות ודגנים",
        ["פחמימות יבשות ודגנים"] = "פסטה, אורז, קטניות ודגנים", ["תבלינים ועשבי תיבול"] = "אפייה, תבלינים וסוכר", ["ממרחים ומתוקים"] = "שמנים וממרחים",
        ["שומנים ושמנים"] = "שמנים וממרחים", ["מוצרי חלב, ביצים ותחליפים"] = "חלב וביצים", ["סוכרים וממתיקים"] = "אפייה, תבלינים וסוכר",
        ["אגוזים וזרעים"] = "חטיפים, אגוזים ופירות יבשים", ["רוטבים ומרינדות"] = "שימורים ורטבים", ["משקאות ומיצים"] = "משקאות", ["שימורים"] = "שימורים ורטבים",
    };
}
