using CommunityToolkit.Mvvm.ComponentModel;
using SQLite;

namespace Recipe_book.Models.Recipes;

/// <summary>Something to prepare ahead for a meal (e.g. "defrost the chicken"). Shows on the home page from AlertTime.</summary>
public class MealPrepTask : ObservableObject
{
    private bool _isDone;

    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    /// <summary>The day of the meal.</summary>
    [Indexed]
    public DateTime Date { get; set; }

    /// <summary>The meal group name (same value as ScheduledMeal.MealType).</summary>
    public string MealType { get; set; }

    public string Text { get; set; }

    /// <summary>From this hour (on Date) the task appears on the home page.</summary>
    public TimeSpan AlertTime { get; set; }

    /// <summary>Crossed out on the home page; tapping again restores it.</summary>
    public bool IsDone { get => _isDone; set => SetProperty(ref _isDone, value); }

    [Ignore] public string TimeText => AlertTime.ToString(@"hh\:mm");
}
