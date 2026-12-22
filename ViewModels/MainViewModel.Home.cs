using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Controls;
using Recipe_book.Models.Recipes;
using Recipe_book.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Recipe_book.ViewModels;

// Home-page actions, in a separate file so MainViewModel.cs needs only small changes.
public partial class MainViewModel
{
    //--------------
    #region Meal cards
    //--------------

    /// <summary>Set by the meals carousel: plays the "meal done" animation for a card before it is removed.</summary>
    public Func<MealGroup, Task> AnimateMealRemoval { get; set; }

    /// <summary>Ticks / unticks one dish. When the last dish of a meal is ticked the card plays its exit animation.</summary>
    [RelayCommand]
    public async Task ToggleMealDoneAsync(ScheduledMealDisplay meal)
    {
        if (meal == null) return;

        await meal.SetDoneAsync(_database, !meal.IsDone);

        var group = TodayMeals.FirstOrDefault(g => g.Meals.Contains(meal));
        if (group?.IsFinished == true) await RemoveMealCardAsync(group);
    }

    /// <summary>"I finished this meal": ticks every dish and removes the card.</summary>
    [RelayCommand]
    public async Task CompleteMealAsync(MealGroup group)
    {
        if (group == null || !TodayMeals.Contains(group)) return;

        foreach (var meal in group.Meals.Where(m => !m.IsDone).ToList())
            await meal.SetDoneAsync(_database, true);

        await RemoveMealCardAsync(group);
    }

    /// <summary>Opens the recipe picker for a meal; the picker refreshes this page before it closes.</summary>
    [RelayCommand]
    public async Task AddRecipeToMealAsync(MealGroup group)
    {
        if (group == null) return;

        var parameters = new Dictionary<string, object>
        {
            { "SelectedDate", group.Date },
            { "MealType", group.GroupName }
        };

        await Shell.Current.GoToAsync("SelectRecipePage", parameters);
    }

    /// <summary>Reloads today's cards and reports when done (answers ScheduleRefreshRequest).</summary>
    public async Task<bool> RefreshTodayAsync()
    {
        await LoadTodayScheduleAsync();
        return true;
    }

    private async Task RemoveMealCardAsync(MealGroup group)
    {
        if (AnimateMealRemoval != null) await AnimateMealRemoval(group);
        TodayMeals.Remove(group);
    }

    #endregion
    //--------------

    //--------------
    #region Prep ahead ("להכין מראש")
    //--------------

    /// <summary>Today's prep tasks whose alert hour has arrived.</summary>
    public ObservableCollection<MealPrepTask> DuePrepTasks { get; } = new();

    [ObservableProperty]
    private bool hasDuePrepTasks;

    private IDispatcherTimer _prepTimer;

    private async Task LoadDuePrepTasksAsync()
    {
        var due = await MealPrepStore.Instance.GetDueAsync(DateTime.Now);

        // Replace only when something changed, to avoid flicker on the timer tick.
        if (!due.Select(t => t.Id).SequenceEqual(DuePrepTasks.Select(t => t.Id)))
        {
            DuePrepTasks.Clear();
            foreach (var task in due) DuePrepTasks.Add(task);
        }

        HasDuePrepTasks = DuePrepTasks.Count > 0;

        // A task becomes due while the app is open: check once a minute.
        if (_prepTimer == null && Application.Current != null)
        {
            _prepTimer = Application.Current.Dispatcher.CreateTimer();
            _prepTimer.Interval = TimeSpan.FromMinutes(1);
            _prepTimer.Tick += async (_, _) => await LoadDuePrepTasksAsync();
            _prepTimer.Start();
        }
    }

    [RelayCommand]
    public async Task CompletePrepTaskAsync(MealPrepTask task)
    {
        if (task == null) return;

        task.IsDone = true;
        await MealPrepStore.Instance.UpdateAsync(task);

        DuePrepTasks.Remove(task);
        HasDuePrepTasks = DuePrepTasks.Count > 0;
    }

    #endregion
    //--------------

    //--------------
    #region Navigation
    //--------------

    [RelayCommand]
    public async Task ShowAllRecipesAsync()
    {
        await Shell.Current.GoToAsync(nameof(Views.SubPages.AllRecipesPage));
    }

    /// <summary>Switches to the meal-schedule tab.</summary>
    [RelayCommand]
    public void GoToFullSchedule()
    {
        Recipe_book.MainPage.SwitchTabAction?.Invoke(2);
    }

    #endregion
    //--------------
}
