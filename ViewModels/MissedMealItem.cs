using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Linq;

namespace Recipe_book.ViewModels;

/// <summary>One row in the "missed meals" sheet: a meal and whether it is going to be ticked.</summary>
public partial class MissedMealItem : ObservableObject
{
    public MealGroup Group { get; }

    public string Title => $"{Group.GroupName} · {Group.TimeText}";
    public string Subtitle { get; }

    [ObservableProperty]
    private bool isSelected = true;

    public MissedMealItem(MealGroup group)
    {
        Group = group;
        Subtitle = string.Join(", ", group.Meals.Select(m => m.RecipeDetails.Title));
    }

    [RelayCommand]
    private void Toggle() => IsSelected = !IsSelected;
}
