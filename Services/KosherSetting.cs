namespace Recipe_book.Services;

/// <summary>The "show kosher type" setting. When it is off the recipes have no kosher field and meal suggestions ignore kosher rules.</summary>
public static class KosherSetting
{
    public const string Dairy = "חלבי", Meat = "בשרי", Parve = "פרווה";
    private const string Key = "KosherEnabled";

    public static bool IsOn
    {
        get => Preferences.Default.Get(Key, false);
        set => Preferences.Default.Set(Key, value);
    }
}
