using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Recipe_book.Models.Recipes;
using Recipe_book.Services;
using System.Linq;
using System.Threading.Tasks;

namespace Recipe_book.ViewModels;

// Schedule-page side of "meal done" and "prep ahead", in its own file so WeeklyScheduleViewModel.cs stays untouched.
public partial class WeeklyScheduleViewModel
{
    /// <summary>
    /// Ticks the whole meal; if it is already done, un-ticks it and every dish returns to "not done".
    /// </summary>
    [RelayCommand]
    public async Task ToggleGroupDoneAsync(MealGroup group)
    {
        if (group == null || !group.HasMealsNow()) return;

        bool done = !group.IsFinished;
        foreach (var meal in group.Meals.Where(m => m.IsDone != done).ToList())
            await meal.SetDoneAsync(_database, done);

        group.RefreshDone();
        WeakReferenceMessenger.Default.Send("MealDoneChanged");
    }

    [RelayCommand]
    public async Task AddPrepTaskAsync(MealGroup group)
    {
        if (group == null || string.IsNullOrWhiteSpace(group.NewPrepText)) return;

        var task = new MealPrepTask
        {
            Date = group.Date.Date,
            MealType = group.GroupName,
            Text = group.NewPrepText.Trim(),
            AlertTime = group.NewPrepTime
        };

        await MealPrepStore.Instance.AddAsync(task);
        group.PrepTasks.Add(task);
        group.NewPrepText = string.Empty;

        WeakReferenceMessenger.Default.Send("PrepTasksChanged");
    }

    [RelayCommand]
    public async Task RemovePrepTaskAsync(MealPrepTask task)
    {
        if (task == null) return;

        await MealPrepStore.Instance.DeleteAsync(task);

        foreach (var group in SelectedDay.MealGroups)
            if (group.PrepTasks.Remove(task)) break;

        WeakReferenceMessenger.Default.Send("PrepTasksChanged");
    }
}
