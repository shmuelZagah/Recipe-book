using Microsoft.Maui.Layouts;
using Recipe_book.Helpers;

namespace Recipe_book.Views.Pages;

/// <summary>Asks which category a new product belongs to: the likely ones first, then every category as a tap-able tile. Use <see cref="Prompts.ChooseCategoryAsync"/>.</summary>
public partial class CategoryPickerPage : ContentPage
{
    /// <summary>Every colour comes from Resources/Styles/Colors.xaml.</summary>
    private static Color Palette(string key) => Application.Current!.Resources.TryGetValue(key, out var color) ? (Color)color : Colors.Magenta; // magenta = a key missing from Colors.xaml

    static readonly Dictionary<string, string> Icons = new()
    {
        ["ירקות ופירות"] = "🥬", ["לחם ומאפים"] = "🍞", ["חלב וביצים"] = "🥛", ["בשר, עוף ודגים"] = "🥩", ["שימורים ורטבים"] = "🥫",
        ["דגנים וקטניות"] = "🍝", ["אפייה וסוכר"] = "🧁", ["תבלינים"] = "🧂", ["חטיפים ואגוזים"] = "🥜", ["פעוטות ותינוקות"] = "🍼", ["שמנים וממרחים"] = "🫒",
        ["משקאות"] = "🥤", ["קפואים"] = "❄️", ["ניקיון והיגיינה"] = "🧴", ["כללי"] = "📦",
    };

    readonly TaskCompletionSource<(string Category, bool Remember)?> _result = new();

    public Task<(string Category, bool Remember)?> Result => _result.Task;

    public CategoryPickerPage(string product, IReadOnlyList<string> suggestions)
    {
        InitializeComponent();
        TitleLabel.Text = $"לאיזו מחלקה שייך '{product}'?";

        SuggestionsBox.IsVisible = suggestions.Count > 0;
        foreach (var category in suggestions) SuggestionsLayout.Add(Tile(category, highlighted: true));
        foreach (var category in AppConstants.ShoppingCategories.Where(c => c != "כללי")) AllLayout.Add(Tile(category, highlighted: false));
    }

    View Tile(string category, bool highlighted)
    {
        var tile = new Border
        {
            Margin = 3, Padding = new Thickness(6, 8), HeightRequest = 76, // one fixed height: the icon on top, the name (up to two lines) below
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
            Stroke = highlighted ? Palette("Tertiary") : Palette("FieldBorder"),
            StrokeThickness = highlighted ? 2 : 1,
            BackgroundColor = Palette("White"),
            Content = new Label { Text = $"{Icons.GetValueOrDefault(category, "📦")}\n{category}", FontSize = 14, LineBreakMode = LineBreakMode.WordWrap, TextColor = Palette("Black"), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center },
        };
        FlexLayout.SetBasis(tile, new FlexBasis(0.47f, isRelative: true));
        FlexLayout.SetGrow(tile, 1);
        tile.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => Finish((category, true))) });
        return tile;
    }

    void OnSkipClicked(object sender, EventArgs e) => Finish(("כללי", false)); // not remembered, so it is asked again next time
    void OnCancelClicked(object sender, EventArgs e) => Finish(null);

    async void Finish((string Category, bool Remember)? choice)
    {
        _result.TrySetResult(choice);
        await Navigation.PopModalAsync();
    }

    // the system back button: nothing was chosen
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _result.TrySetResult(null);
    }
}
