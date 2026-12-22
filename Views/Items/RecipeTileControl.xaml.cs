namespace Recipe_book.Views.Items;

/// <summary>Small recipe card for horizontal rows: image, name, rating, optional prep time / servings and caption.</summary>
public partial class RecipeTileControl : ContentView
{
    public static readonly BindableProperty RecipeNameProperty =
        BindableProperty.Create(nameof(RecipeName), typeof(string), typeof(RecipeTileControl), string.Empty);

    public static readonly BindableProperty RecipeImageProperty =
        BindableProperty.Create(nameof(RecipeImage), typeof(string), typeof(RecipeTileControl), string.Empty);

    public static readonly BindableProperty RecipeRatingProperty =
        BindableProperty.Create(nameof(RecipeRating), typeof(double), typeof(RecipeTileControl), 0.0);

    public static readonly BindableProperty RecipePrepTimeProperty =
        BindableProperty.Create(nameof(RecipePrepTime), typeof(string), typeof(RecipeTileControl), string.Empty,
            propertyChanged: (b, _, _) => ((RecipeTileControl)b).RaiseDetailsChanged());

    public static readonly BindableProperty RecipeServingsProperty =
        BindableProperty.Create(nameof(RecipeServings), typeof(string), typeof(RecipeTileControl), string.Empty,
            propertyChanged: (b, _, _) => ((RecipeTileControl)b).RaiseDetailsChanged());

    public static readonly BindableProperty CaptionProperty =
        BindableProperty.Create(nameof(Caption), typeof(string), typeof(RecipeTileControl), string.Empty,
            propertyChanged: (b, _, _) => ((RecipeTileControl)b).OnPropertyChanged(nameof(HasCaption)));

    public string RecipeName { get => (string)GetValue(RecipeNameProperty); set => SetValue(RecipeNameProperty, value); }
    public string RecipeImage { get => (string)GetValue(RecipeImageProperty); set => SetValue(RecipeImageProperty, value); }
    public double RecipeRating { get => (double)GetValue(RecipeRatingProperty); set => SetValue(RecipeRatingProperty, value); }
    public string RecipePrepTime { get => (string)GetValue(RecipePrepTimeProperty); set => SetValue(RecipePrepTimeProperty, value); }
    public string RecipeServings { get => (string)GetValue(RecipeServingsProperty); set => SetValue(RecipeServingsProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }

    public bool HasCaption => !string.IsNullOrEmpty(Caption);
    public bool HasPrepTime => !string.IsNullOrWhiteSpace(RecipePrepTime);
    public bool HasServings => !string.IsNullOrWhiteSpace(RecipeServings);
    public bool HasDetails => HasPrepTime || HasServings;

    private void RaiseDetailsChanged()
    {
        OnPropertyChanged(nameof(HasPrepTime));
        OnPropertyChanged(nameof(HasServings));
        OnPropertyChanged(nameof(HasDetails));
    }

    public RecipeTileControl() => InitializeComponent();
}
