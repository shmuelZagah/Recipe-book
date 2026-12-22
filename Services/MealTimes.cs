using System.Globalization;

namespace Recipe_book.Services;

/// <summary>The usual time of each meal group (by name), kept in app preferences.</summary>
public static class MealTimes
{
    private static string Key(string groupName) => $"MealTime:{groupName}";

    public static TimeSpan Get(string groupName)
    {
        var saved = Preferences.Default.Get(Key(groupName), string.Empty);
        if (TimeSpan.TryParseExact(saved, @"hh\:mm", CultureInfo.InvariantCulture, out var time))
            return time;

        return groupName switch
        {
            "בוקר" => new TimeSpan(8, 0, 0),
            "צהריים" => new TimeSpan(13, 0, 0),
            "ערב" => new TimeSpan(19, 0, 0),
            _ => new TimeSpan(12, 0, 0)
        };
    }

    public static void Set(string groupName, TimeSpan time)
        => Preferences.Default.Set(Key(groupName), time.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
}
