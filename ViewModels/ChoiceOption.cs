using CommunityToolkit.Mvvm.ComponentModel;

namespace Recipe_book.ViewModels;

/// <summary>One selectable choice (a dish type or a kosher type) shown as a chip or a segment in the editor.</summary>
public partial class ChoiceOption : ObservableObject
{
    public string Name { get; init; } = "";

    /// <summary>The column the choice sits in.</summary>
    public int Index { get; init; }

    [ObservableProperty]
    private bool isSelected;
}
