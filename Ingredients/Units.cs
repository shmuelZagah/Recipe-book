namespace Recipe_book.Ingredients;

/// <summary>The built-in units and the weight/volume arithmetic around them.</summary>
public static class Units
{
    /// <summary>"No unit" (kept as the stored value for compatibility with existing data).</summary>
    public const string None = "יחידות";

    /// <summary>lemma|plural|aliases (comma separated). Spelling variants of quotes (ק"ג / ק״ג) need no alias.</summary>
    public static readonly string[] Seed =
    {
        "גרם|גרם|גר,גרמים,ג", "ק״ג|ק״ג|קילו,קילוגרם,קילוגרמים", "מ״ל|מ״ל|מיליליטר,מיליליטרים", "ליטר|ליטר|ליטרים,ל",
        "כוס|כוסות", "כף|כפות", "כפית|כפיות",
        "חבילה|חבילות|חבילת", "חפיסה|חפיסות|חפיסת", "שישייה|שישיות|שישיית", "שלישייה|שלישיות|שלישיית", "קופסה|קופסאות|קופסא,קופסאת,קופסות,קופסת,כופסה,כופסא,כופסאות", "פחית|פחיות", "שקית|שקיות", "בקבוק|בקבוקים|בקבוקי",
        "צנצנת|צנצנות", "מארז|מארזים|מארזי", "גליל|גלילים|גלילי", "קרטון|קרטונים|קרטוני", "ארגז|ארגזים|ארגזי", "גביע|גביעים|גביעי",
        "פרוסה|פרוסות", "טבלה|טבלאות", "כיכר|כיכרות", "מיכל|מיכלים", "קובייה|קוביות", "גבעול|גבעולים", "מגש|מגשים", "שן|שיניים|שיני", "ראש|ראשים", "חופן|חופנים", "קורט|קורט", "צרור|צרורות|צרורי", "ענף|ענפים|ענפי", "עלה|עלים|עלי",
        "יחידות|יחידות|יחידה,יח",
    };

    /// <summary>Units that measure the product itself ("2 כוסות קמח"). Any other unit is a container ("2 חבילות של פסטה").</summary>
    static readonly HashSet<string> Measures = new() { "גרם", "ק״ג", "מ״ל", "ליטר", "כוס", "כף", "כפית" };

    public static bool IsMeasure(string unit) => Measures.Contains(unit);

    /// <summary>Parts of a plant are written without "של": "ראש שום", "שן שום", "עלה דפנה".</summary>
    static readonly HashSet<string> Parts = new() { "ראש", "שן", "גבעול", "ענף", "עלה" };

    public static bool IsPart(string unit) => Parts.Contains(unit);

    /// <summary>A cup is a volume; a spoon and a teaspoon are fractions of it. A cup of the ingredient weighs what its conversion says.</summary>
    static readonly Dictionary<string, double> CupFraction = new() { ["כוס"] = 1, ["כף"] = 1 / 16.0, ["כפית"] = 1 / 48.0 };
    const double CupMilliliters = 240;

    /// <summary>Cups and spoons belong to recipes. A shopping list does not use them.</summary>
    public static bool IsCookingMeasure(string unit) => CupFraction.ContainsKey(unit);

    /// <summary>
    /// For the shopping list: cups and spoons become whole grams (or whatever the ingredient's base unit is) when a cup of it has a known weight, otherwise millilitres.
    /// Every other unit is returned as it is.
    /// </summary>
    public static (double Quantity, string Unit) ToShopping(double quantity, string unit, double amountPerCup, string baseUnit) =>
        !CupFraction.TryGetValue(unit, out var fraction) ? (quantity, unit)
        : amountPerCup > 0 ? (Math.Ceiling(quantity * fraction * amountPerCup), baseUnit)
        : (Math.Ceiling(quantity * fraction * CupMilliliters), "מ״ל");

    /// <summary>Weight and volume are added in grams / millilitres; every other unit stays as it is.</summary>
    public static (double Quantity, string Unit) ToBase(double quantity, string unit) => unit switch
    {
        "ק״ג" => (quantity * 1000, "גרם"),
        "ליטר" => (quantity * 1000, "מ״ל"),
        _ => (quantity, unit),
    };

    /// <summary>The unit a quantity is counted in once converted to base: ק״ג and גרם are the same family.</summary>
    public static string Family(string unit) => ToBase(1, unit).Unit;

    /// <summary>1500 גרם -> 1.5 ק״ג.</summary>
    public static (double Quantity, string Unit) Humanize(double quantity, string unit) => (quantity >= 1000, unit) switch
    {
        (true, "גרם") => (quantity / 1000, "ק״ג"),
        (true, "מ״ל") => (quantity / 1000, "ליטר"),
        _ => (quantity, unit),
    };
}
