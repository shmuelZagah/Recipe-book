using System.ComponentModel;
using Recipe_book.ViewModels;
using Recipe_book.Views.Layouts;

namespace Recipe_book.Views.Pages;

/// <summary>
/// Code-behind for the ShoppingListPage.
/// Implements ISwipeAwarePage to enforce main page navigation for any horizontal swipe.
/// </summary>
public partial class ShoppingListPage : ContentView, ISwipeAwarePage
{
    #region Constructor & Initialization
    public ShoppingListPage(ShoppingListViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;

        this.Loaded += OnPageLoaded;
    }

    private async void OnPageLoaded(object sender, EventArgs e)
    {
        if (BindingContext is ShoppingListViewModel vm)
        {
            vm.PropertyChanged -= OnViewModelPropertyChanged;
            vm.PropertyChanged += OnViewModelPropertyChanged;

            await vm.InitializeAutoLoadAsync();
        }
    }

    // Handles the caret icon rotation only
    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShoppingListViewModel.IsListsMenuOpen))
        {
            if (BindingContext is ShoppingListViewModel vm)
            {
                var caretIcon = this.FindByName<Image>("CaretIcon");
                if (caretIcon != null)
                {
                    if (vm.IsListsMenuOpen)
                        caretIcon.RotateTo(180, 250, Easing.CubicOut);
                    else
                        caretIcon.RotateTo(0, 250, Easing.CubicIn);
                }
            }
        }
    }
    #endregion

    #region Item swipe actions
    // The swipe items sit outside the visual tree of the page, so they hand their item (their binding context) to the view model from here
    private ShoppingListViewModel Vm => (ShoppingListViewModel)BindingContext;

    /// <summary>Every colour comes from Resources/Styles/Colors.xaml.</summary>
    private static Color Palette(string key) => Application.Current!.Resources.TryGetValue(key, out var color) ? (Color)color : Colors.Magenta; // magenta = a key missing from Colors.xaml

    private const double DeleteDistance = 144; // MAUI deletes at 60% of the delete item width (240 in the XAML)

    private void OnEditSwiped(object sender, EventArgs e) => Vm.EditItemDisplayCommand.Execute(((BindableObject)sender).BindingContext);
    private void OnCategorySwiped(object sender, EventArgs e) => Vm.ChangeCategoryCommand.Execute(((BindableObject)sender).BindingContext);
    private void OnDeleteSwiped(object sender, EventArgs e) => Vm.DeleteItemCommand.Execute(((BindableObject)sender).BindingContext);

    // The card turns red step by step while it is pulled to the right
    private void OnItemSwipeChanging(object sender, SwipeChangingEventArgs e)
    {
        if (sender is not SwipeView { Content: Grid card }) return;
        double progress = e.SwipeDirection == SwipeDirection.Right ? Math.Clamp(Math.Abs(e.Offset) / DeleteDistance, 0, 1) : 0; // fully red only at the point where letting go deletes
        var (start, end) = (Palette("White"), Palette("SwipeDelete"));
        card.BackgroundColor = new Color(start.Red + (end.Red - start.Red) * (float)progress, start.Green + (end.Green - start.Green) * (float)progress, start.Blue + (end.Blue - start.Blue) * (float)progress); // towards the colour of the delete action
    }

    private void OnItemSwipeEnded(object sender, SwipeEndedEventArgs e)
    {
        if (sender is SwipeView { Content: Grid card }) card.BackgroundColor = Palette("White");
    }

    // Rows are recycled: a row must never come back tinted
    private void OnItemContextChanged(object sender, EventArgs e)
    {
        if (sender is SwipeView { Content: Grid card }) card.BackgroundColor = Palette("White");
    }
    #endregion

    #region ISwipeAwarePage Implementation
    public SwipeAction GetSwipeAction(double totalX, double startX, double startY)
    {
        // Over the list the items own the horizontal swipe (edit, category, delete); everywhere else it still switches the main tabs
        bool overList = TopHeader != null && QuickBar != null && startY > TopHeader.Height && startY < QuickBar.Y;
        bool hasItems = BindingContext is ShoppingListViewModel { GroupedShoppingItems.Count: > 0 };
        return overList && hasItems ? SwipeAction.NativeChildScroll : SwipeAction.MainPageSwipe;
    }

    public void StartInnerSwipe() { }
    public void RunningInnerSwipe(double deltaX) { }
    public void CompletedInnerSwipe(double deltaX, double screenWidth) { }
    #endregion
}