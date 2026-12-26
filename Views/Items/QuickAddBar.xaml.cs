using System.Windows.Input;

namespace Recipe_book.Views.Items;

/// <summary>A one-line "type and send" input with an attached plus button. Raises <see cref="Command"/> on send or on a plus tap.</summary>
public partial class QuickAddBar : ContentView
{
    public QuickAddBar() => InitializeComponent();

    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(QuickAddBar), string.Empty, BindingMode.TwoWay);
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public static readonly BindableProperty PlaceholderProperty = BindableProperty.Create(nameof(Placeholder), typeof(string), typeof(QuickAddBar), string.Empty);
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(QuickAddBar));
    public ICommand Command { get => (ICommand)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    /// <summary>Several lines: the text grows with what is typed (up to about five lines) and only the plus sends it. Used for recipe steps.</summary>
    public static readonly BindableProperty IsMultilineProperty = BindableProperty.Create(nameof(IsMultiline), typeof(bool), typeof(QuickAddBar), false,
        propertyChanged: (bar, _, _) => ((QuickAddBar)bar).ApplyMode());
    public bool IsMultiline { get => (bool)GetValue(IsMultilineProperty); set => SetValue(IsMultilineProperty, value); }

    private InputView Input => IsMultiline ? InputEditor : InputEntry;

    private void ApplyMode()
    {
        InputEntry.IsVisible = !IsMultiline;
        InputEditor.IsVisible = IsMultiline;
    }

    const double PlusReveal = 44; // how far the pill slides to uncover the plus

    // Keeps the keyboard open after sending so several items can be typed in a row
    private void OnEntryCompleted(object sender, EventArgs e) => Dispatcher.Dispatch(() => Input.Focus());

    private void OnPlusClicked(object sender, EventArgs e)
    {
        if (Command?.CanExecute(null) == true) Command.Execute(null);
        Input.Focus();
    }

    private void OnEntryFocused(object sender, FocusEventArgs e) => SetExpanded(true);

    // Short delay so a tap on the plus is not lost to the collapse, and so the refocus after sending does not flicker
    private void OnEntryUnfocused(object sender, FocusEventArgs e) =>
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () => { if (!Input.IsFocused) SetExpanded(false); });

    private void SetExpanded(bool expanded)
    {
        PlusSegment.InputTransparent = !expanded;
        this.AbortAnimation("slide");
        double from = Pill.Margin.Left, to = expanded ? PlusReveal : 0;
        this.Animate("slide", v =>
        {
            Pill.Margin = new Thickness(v, 0, 0, 0);
            PlusSegment.Opacity = v / PlusReveal;
        }, from, to, length: 220, easing: Easing.CubicOut);
    }
}
