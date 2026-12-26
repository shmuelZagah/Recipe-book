using Recipe_book.Models.Recipes;
using Recipe_book.Services;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Recipe_book.ViewModels;

// Home / schedule helpers for MealGroup, kept in a separate file so WeeklyScheduleViewModel.cs stays untouched.
public partial class MealGroup
{
    //--------------
    #region Done state
    //--------------

    public bool HasMeals => Meals.Count > 0;
    public bool IsEmpty => Meals.Count == 0;

    /// <summary>True when the group has dishes and all of them are done.</summary>
    public bool IsFinished => Meals.Count > 0 && Meals.All(m => m.IsDone);

    /// <summary>Call after changing dishes so bindings to IsFinished refresh.</summary>
    public void RefreshDone() => OnPropertyChanged(nameof(IsFinished));

    public bool HasMealsNow() => Meals.Count > 0;

    /// <summary>The home card shows all its dishes (opened with "N more"). Only the card reads it.</summary>
    public bool IsCardExpanded { get; set; }

    #endregion
    //--------------

    //--------------
    #region Meal time
    //--------------

    private TimeSpan? _time;
    private string _savedName;

    /// <summary>
    /// The usual time of this meal (saved per group name). Edited in the meal-editing page and
    /// persisted by SaveTimeAsync, so it survives a rename made in the same edit.
    /// </summary>
    public TimeSpan Time
    {
        get
        {
            _savedName ??= GroupName;
            return _time ??= MealTimes.Get(GroupName);
        }
        set
        {
            if (Time == value) return;
            _time = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TimeText));
        }
    }

    public string TimeText => Time.ToString(@"hh\:mm");

    public async Task SaveTimeAsync()
    {
        MealTimes.Set(GroupName, Time);

        if (_savedName != GroupName)
        {
            await MealPrepStore.Instance.RenameMealAsync(Date, _savedName, GroupName);
            _savedName = GroupName;
        }
    }

    #endregion
    //--------------

    //--------------
    #region Prep tasks ("what to prepare for this meal")
    //--------------

    private readonly ObservableCollection<MealPrepTask> _prepTasks = new();
    private bool _prepLoaded;
    private TimeSpan? _newPrepTime;

    /// <summary>Loaded from the database the first time the UI asks for it.</summary>
    public ObservableCollection<MealPrepTask> PrepTasks
    {
        get
        {
            if (!_prepLoaded)
            {
                _prepLoaded = true;
                _ = LoadPrepTasksAsync();
            }
            return _prepTasks;
        }
    }

    private string _newPrepText;
    public string NewPrepText
    {
        get => _newPrepText;
        set { _newPrepText = value; OnPropertyChanged(); }
    }

    /// <summary>Alert hour for the task being typed. Defaults to one hour before the meal.</summary>
    public TimeSpan NewPrepTime
    {
        get => _newPrepTime ?? (Time > TimeSpan.FromHours(1) ? Time - TimeSpan.FromHours(1) : TimeSpan.Zero);
        set { _newPrepTime = value; OnPropertyChanged(); }
    }

    private async Task LoadPrepTasksAsync()
    {
        foreach (var task in await MealPrepStore.Instance.GetForMealAsync(Date, GroupName))
            _prepTasks.Add(task);
    }

    #endregion
    //--------------
}
