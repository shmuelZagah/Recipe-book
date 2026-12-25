using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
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
    public Func<MealGroup, Action, Task> AnimateMealRemoval { get; set; }

    /// <summary>Ticks / unticks one dish. When the last dish of a meal is ticked the card plays its exit animation.</summary>
    [RelayCommand]
    public async Task ToggleMealDoneAsync(ScheduledMealDisplay meal)
    {
        if (meal == null) return;

        await meal.SetDoneAsync(_database, !meal.IsDone);

        var group = TodayMeals.FirstOrDefault(g => g.Meals.Contains(meal));
        if (group?.IsFinished == true) await RemoveMealCardAsync(group);

        NotifyScheduleChanged();
    }

    /// <summary>"I finished this meal": ticks every dish and removes the card.</summary>
    [RelayCommand]
    public async Task CompleteMealAsync(MealGroup group)
    {
        if (group == null || !TodayMeals.Contains(group)) return;

        foreach (var meal in group.Meals.Where(m => !m.IsDone).ToList())
            await meal.SetDoneAsync(_database, true);

        await RemoveMealCardAsync(group);
        NotifyScheduleChanged();
    }

    /// <summary>Tap on a dish that wasn't made yet opens its recipe.</summary>
    [RelayCommand]
    public async Task OpenDishAsync(ScheduledMealDisplay meal)
    {
        if (meal == null || meal.IsDone) return;

        await OpenRecipeAsync(meal.RecipeDetails);
    }

    private bool _notifyingSelf;

    /// <summary>
    /// Tells the other pages (schedule) that dishes changed. This page already shows the new state,
    /// so it only refreshes the prep list, after the animation has finished.
    /// </summary>
    private void NotifyScheduleChanged()
    {
        _notifyingSelf = true;
        try { WeakReferenceMessenger.Default.Send("ScheduleChanged"); }
        finally { _notifyingSelf = false; }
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
        if (AnimateMealRemoval != null) await AnimateMealRemoval(group, () => TodayMeals.Remove(group));
        else TodayMeals.Remove(group);
    }

    #endregion
    //--------------

    //--------------
    #region Prep ahead ("להכין מראש")
    //--------------

    /// <summary>Today's prep tasks whose alert hour has arrived, for meals that are not finished yet.</summary>
    /// <remarks>Replaced as a whole on change, so the list on screen is rebuilt.</remarks>
    [ObservableProperty]
    private List<MealPrepTask> duePrepTasks = new();

    [ObservableProperty]
    private bool hasDuePrepTasks;

    private IDispatcherTimer _prepTimer;

    private async Task LoadDuePrepTasksAsync()
    {
        DateTime today = DateTime.Today;
        var meals = await _database.GetScheduledMealsAsync(today, today.AddDays(1));

        // A finished meal no longer needs its preparations (they come back if "done" is cancelled)
        var finished = meals.Where(m => m.Date.Date == today)
                            .GroupBy(m => m.MealType)
                            .Where(g => g.All(m => m.IsDone))
                            .Select(g => g.Key)
                            .ToHashSet();

        var due = SortForHome((await MealPrepStore.Instance.GetDueAsync(DateTime.Now))
                  .Where(t => !finished.Contains(t.MealType)));

        // Replace only when something changed, to avoid flicker on the timer tick.
        if (!due.Select(t => (t.Id, t.Text, t.IsDone)).SequenceEqual(DuePrepTasks.Select(t => (t.Id, t.Text, t.IsDone))))
        {
            DuePrepTasks = due;
        }

        HasDuePrepTasks = DuePrepTasks.Count > 0;

        await ScheduleNextPrepCheckAsync();
    }

    /// <summary>
    /// One single wake-up at the next alert hour (or at midnight, to clear the old day). No polling.
    /// Called again whenever the tasks change and when the app is resumed.
    /// </summary>
    private async Task ScheduleNextPrepCheckAsync()
    {
        if (Application.Current == null) return;

        if (_prepTimer == null)
        {
            _prepTimer = Application.Current.Dispatcher.CreateTimer();
            _prepTimer.IsRepeating = false;
            _prepTimer.Tick += async (_, _) =>
            {
                try { await LoadDuePrepTasksAsync(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Prep tasks check failed: {ex.Message}"); }
            };
        }

        DateTime now = DateTime.Now;
        TimeSpan next = await MealPrepStore.Instance.GetNextAlertAsync(now) ?? TimeSpan.FromDays(1);

        _prepTimer.Stop();
        _prepTimer.Interval = now.Date + next - now + TimeSpan.FromSeconds(1);
        _prepTimer.Start();
    }

    /// <summary>Tap crosses a task out, another tap restores it.</summary>
    [RelayCommand]
    public async Task TogglePrepTaskAsync(MealPrepTask task)
    {
        if (task == null) return;

        task.IsDone = !task.IsDone;
        await MealPrepStore.Instance.UpdateAsync(task);

        DuePrepTasks = SortForHome(DuePrepTasks); // a crossed-out task glides down
    }

    /// <summary>Open tasks first, the newest on top; crossed-out ones at the bottom.</summary>
    private static List<MealPrepTask> SortForHome(IEnumerable<MealPrepTask> tasks) =>
        tasks.OrderBy(t => t.IsDone).ThenByDescending(t => t.AlertTime).ThenByDescending(t => t.Id).ToList();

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
