using System.Collections;
using System.Windows.Input;

namespace Recipe_book.Views.Items;

/// <summary>
/// A titled horizontal row of items with an optional "show all" link.
/// One control for every suggestion row (long time not made, favorites, quick...).
/// </summary>
public partial class RecipeRowControl : ContentView
{
    public static readonly BindableProperty TitleProperty =
        BindableProperty.Create(nameof(Title), typeof(string), typeof(RecipeRowControl), string.Empty);

    public static readonly BindableProperty ItemsSourceProperty =
        BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(RecipeRowControl), null);

    public static readonly BindableProperty ItemTemplateProperty =
        BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), typeof(RecipeRowControl), null);

    // The link is shown only when a command is bound, so the row can ship before the "all" page exists.
    public static readonly BindableProperty ShowAllCommandProperty =
        BindableProperty.Create(nameof(ShowAllCommand), typeof(ICommand), typeof(RecipeRowControl), null,
            propertyChanged: (b, _, _) => ((RecipeRowControl)b).OnPropertyChanged(nameof(HasShowAll)));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public IEnumerable ItemsSource { get => (IEnumerable)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public DataTemplate ItemTemplate { get => (DataTemplate)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public ICommand ShowAllCommand { get => (ICommand)GetValue(ShowAllCommandProperty); set => SetValue(ShowAllCommandProperty, value); }

    public bool HasShowAll => ShowAllCommand != null;

    public RecipeRowControl() => InitializeComponent();
}
