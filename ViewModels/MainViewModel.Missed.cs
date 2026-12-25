using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recipe_book.Services;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Recipe_book.ViewModels;

// "Meals we missed" sheet, in its own file. One meal: a plain yes / no. Several: yes to all, no, or pick by hand.
public partial class MainViewModel
{
    public ObservableCollection<MissedMealItem> MissedMeals { get; } = new();

    [ObservableProperty] private bool isMissedSheetVisible;
    [ObservableProperty] private bool isManualPickOpen;
    [ObservableProperty] private string missedTitle;
    [ObservableProperty] private string missedSubtitle;
    [ObservableProperty] private string missedYesText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMultiMissed))]
    private bool isSingleMissed;

    public bool IsMultiMissed => !IsSingleMissed;

    /// <summary>Opens the sheet when meals went by since the last answer. Called when the app opens or comes back.</summary>
    public Task CheckMissedMealsAsync()
    {
        if (IsMissedSheetVisible) return Task.CompletedTask;

        var missed = MissedMealsPolicy.Find(TodayMeals, DateTime.Now);
        if (missed.Count == 0) return Task.CompletedTask;

        MissedMeals.Clear();
        foreach (var group in missed) MissedMeals.Add(new MissedMealItem(group));

        IsSingleMissed = missed.Count == 1;
        MissedTitle = IsSingleMissed ? $"סיימת את ארוחת {missed[0].GroupName}?" : $"פספסת {missed.Count} ארוחות היום";
        MissedSubtitle = IsSingleMissed ? MissedMeals[0].Subtitle : "לסמן אותן כבוצעו?";
        MissedYesText = IsSingleMissed ? "כן" : "כן, סמן הכל";
        IsManualPickOpen = false;
        IsMissedSheetVisible = true;

        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task ConfirmAllMissedAsync() => FinishMissedAsync(MissedMeals.ToList());

    [RelayCommand]
    private Task ConfirmSelectedMissedAsync() => FinishMissedAsync(MissedMeals.Where(m => m.IsSelected).ToList());

    [RelayCommand]
    private void DismissMissed()
    {
        MissedMealsPolicy.MarkAnswered(DateTime.Now);
        IsMissedSheetVisible = false;
    }

    [RelayCommand]
    private void ToggleManualPick() => IsManualPickOpen = !IsManualPickOpen;

    private async Task FinishMissedAsync(System.Collections.Generic.List<MissedMealItem> chosen)
    {
        MissedMealsPolicy.MarkAnswered(DateTime.Now);
        IsMissedSheetVisible = false;
        await Task.Delay(300); // the sheet slides away first

        foreach (var item in chosen)
        {
            foreach (var meal in item.Group.Meals.Where(m => !m.IsDone).ToList())
                await meal.SetDoneAsync(_database, true);

            if (TodayMeals.Contains(item.Group)) await RemoveMealCardAsync(item.Group);
        }

        NotifyScheduleChanged();
    }
}
