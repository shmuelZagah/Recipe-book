using Recipe_book.ViewModels;
using System.Globalization;

namespace Recipe_book.Services;

/// <summary>
/// Which of today's meals went by without being ticked, and when we last asked about them.
/// A meal counts as passed an hour after its time. After an answer ("no" or a choice) we only ask
/// again about meals that pass after that answer.
/// </summary>
public static class MissedMealsPolicy
{
    private const string Key = "MissedMeals:LastAnswer";
    private static readonly TimeSpan Grace = TimeSpan.FromHours(1);

    private static DateTime LastAnswer
    {
        get
        {
            var saved = Preferences.Default.Get(Key, string.Empty);
            return DateTime.TryParse(saved, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
                ? time
                : DateTime.MinValue;
        }
    }

    public static void MarkAnswered(DateTime now)
        => Preferences.Default.Set(Key, now.ToString("o", CultureInfo.InvariantCulture));

    /// <summary>Meals with dishes left to tick whose "passed" moment is after the last answer and before now.</summary>
    public static List<MealGroup> Find(IEnumerable<MealGroup> groups, DateTime now)
    {
        var lastAnswer = LastAnswer;

        return groups
            .Where(g => g.Meals.Any(m => !m.IsDone))
            .Where(g =>
            {
                var passedAt = g.Date.Date + g.Time + Grace;
                return passedAt <= now && passedAt > lastAnswer;
            })
            .OrderBy(g => g.Time)
            .ToList();
    }
}
