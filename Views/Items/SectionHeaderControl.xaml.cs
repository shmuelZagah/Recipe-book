using System.Windows.Input;

namespace Recipe_book.Views.Items;

/// <summary>Section title with an optional link on the opposite side (shown only when a command is bound).</summary>
public partial class SectionHeaderControl : ContentView
{
    public static readonly BindableProperty TitleProperty =
        BindableProperty.Create(nameof(Title), typeof(string), typeof(SectionHeaderControl), string.Empty);

    public static readonly BindableProperty LinkTextProperty =
        BindableProperty.Create(nameof(LinkText), typeof(string), typeof(SectionHeaderControl), string.Empty);

    public static readonly BindableProperty LinkCommandProperty =
        BindableProperty.Create(nameof(LinkCommand), typeof(ICommand), typeof(SectionHeaderControl), null,
            propertyChanged: (b, _, _) => ((SectionHeaderControl)b).OnPropertyChanged(nameof(HasLink)));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string LinkText { get => (string)GetValue(LinkTextProperty); set => SetValue(LinkTextProperty, value); }
    public ICommand LinkCommand { get => (ICommand)GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }

    public bool HasLink => LinkCommand != null;

    public SectionHeaderControl() => InitializeComponent();
}
