namespace Recipe_book.Helpers;

/// <summary>
/// Contains global constants used across the application.
/// </summary>
public static class AppConstants
{
    // A single source of truth for all shopping categories, in the order of a walk through the supermarket
    public static readonly string[] ShoppingCategories =
    {
        "ירקות ופירות", "לחם ומאפים", "חלב וביצים", "בשר, עוף ודגים", "שימורים ורטבים", "דגנים וקטניות",
        "אפייה וסוכר", "תבלינים", "חטיפים ואגוזים", "שמנים וממרחים", "משקאות", "קפואים", "פעוטות ותינוקות", "ניקיון והיגיינה", "כללי"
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
        ["בשרים ודגים"] = "בשר, עוף ודגים", ["מוצרי אפייה בסיסיים"] = "אפייה וסוכר", ["קטניות"] = "דגנים וקטניות",
        ["פחמימות יבשות ודגנים"] = "דגנים וקטניות", ["תבלינים ועשבי תיבול"] = "תבלינים", ["ממרחים ומתוקים"] = "שמנים וממרחים",
        ["שומנים ושמנים"] = "שמנים וממרחים", ["מוצרי חלב, ביצים ותחליפים"] = "חלב וביצים", ["סוכרים וממתיקים"] = "אפייה וסוכר",
        ["אגוזים וזרעים"] = "חטיפים ואגוזים", ["רוטבים ומרינדות"] = "שימורים ורטבים", ["משקאות ומיצים"] = "משקאות", ["שימורים"] = "שימורים ורטבים",
        // names of the previous version of the list
        ["פסטה, אורז, קטניות ודגנים"] = "דגנים וקטניות", ["חטיפים, אגוזים ופירות יבשים"] = "חטיפים ואגוזים", ["אפייה, תבלינים וסוכר"] = "אפייה וסוכר",
    };

    /// <summary>Products the shipped dictionary moved to a more precise category (From -> To). Applied to saved products and list items once the dictionary says so.</summary>
    public static readonly (string From, string To)[] Moves = { ("אפייה וסוכר", "תבלינים"), ("ניקיון והיגיינה", "פעוטות ותינוקות") };
}
