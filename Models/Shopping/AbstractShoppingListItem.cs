using SQLite;
using CommunityToolkit.Mvvm.ComponentModel;
using Recipe_book.Ingredients;

namespace Recipe_book.Models.Shopping;

/// <summary>
/// Represents an item within an abstract shopping list template.
/// </summary>
public partial class AbstractShoppingListItem : ObservableObject, IShoppingLine
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    [Indexed]
    public int ListId { get; set; }

    public string Name { get; set; }
    public string Category { get; set; }
    public double Quantity { get; set; }
    public string Unit { get; set; }

    private string displayText;
    public string PluralName { get; set; }
    public string CustomDisplay { get; set; }

    /// <summary>Free text shown under the item: what the parser set aside (size, percentage, what is inside a pack) or what the user typed.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasNote))]
    private string note = "";

    [Ignore] public bool HasNote => !string.IsNullOrWhiteSpace(Note);
    public string DisplayText
    {
        get => displayText;
        set => SetProperty(ref displayText, value);
    }

    public void UpdateDisplayText() => DisplayText = string.IsNullOrWhiteSpace(CustomDisplay)
        ? Formatter.Format(Quantity, Unit, Name, Lexicon.Current)
        : $"{Quantity:0.##} {CustomDisplay}"; // text typed by hand for a shared item
}
