using Microsoft.Maui.Controls;
using Recipe_book.ViewModels;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Recipe_book.Views.Items;

public partial class DailyMealsControl : ContentView
{
    // Must match WidthRequest of the card in DailyMealsControl.xaml
    private const double CardWidth = 310;

    private IDispatcherTimer _snapTimer;
    private bool _isSnapping;
    private bool _isLoaded;

    // Store the time of the last scroll event to implement a debounce mechanism
    private DateTime _lastScrollTime;

    public DailyMealsControl()
    {
        InitializeComponent();
        this.Loaded += OnControlLoaded;
    }

    private void OnControlLoaded(object sender, EventArgs e)
    {
        if (_isLoaded) return;
        _isLoaded = true;

        // Initialize the timer for snapping the closest card to the center
        _snapTimer = Application.Current.Dispatcher.CreateTimer();
        _snapTimer.Interval = TimeSpan.FromMilliseconds(250);
        _snapTimer.Tick += OnSnapTimerTick;

        // Re-center and refresh the dots whenever a card is added or removed
        CardsContainer.ChildAdded += (_, _) => Dispatcher.Dispatch(OnCardsChanged);
        CardsContainer.ChildRemoved += (_, _) => Dispatcher.Dispatch(OnCardsChanged);
        DotsContainer.ChildAdded += (_, _) => UpdateDots();
        DotsContainer.ChildRemoved += (_, _) => UpdateDots();

        UpdateCardsEffect();
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();

        // The view model asks this control to play the exit animation before it removes a finished card
        if (BindingContext is MainViewModel vm)
            vm.AnimateMealRemoval = PlayRemoveAsync;
    }

    /// <summary>
    /// "Meal done" effect: a small pop, then the card shrinks, floats up and fades out.
    /// The card is removed while everything is hidden, and the next one slides in.
    /// </summary>
    public async Task PlayRemoveAsync(MealGroup group, Action remove)
    {
        var cards = CardsContainer.Children.OfType<VisualElement>().ToList();
        var card = cards.FirstOrDefault(c => c.BindingContext == group);

        // No card on screen, or an animation is already running (double tap): just remove.
        if (card == null || _isTransitioning)
        {
            remove();
            return;
        }

        // Who comes in next: the card on the left (a later meal) slides in from the left;
        // if this was the last one, the previous card slides in from the right.
        int index = cards.IndexOf(card);
        int next = index < cards.Count - 1 ? index : Math.Max(0, index - 1);
        int direction = index < cards.Count - 1 ? -1 : 1;

        _isTransitioning = true;
        _snapTimer?.Stop();
        try
        {
            await card.ScaleTo(card.Scale * 1.06, 120, Easing.CubicOut);

            var exit = cards.Where(c => c != card).Select(c => c.FadeTo(0, 300, Easing.CubicIn)).ToList();
            exit.Add(card.ScaleTo(0.6, 300, Easing.CubicIn));
            exit.Add(card.FadeTo(0, 300, Easing.CubicIn));
            exit.Add(card.TranslateTo(0, -40, 300, Easing.CubicIn));
            await Task.WhenAll(exit);

            CardsContainer.Opacity = 0;
            remove();
            await Task.Delay(60); // let the layout settle after the removal

            await ScrollToCardAsync(next);
            _isTransitioning = false;
            ResetCards();
            UpdateCardsEffect();

            CardsContainer.TranslationX = direction * 160;
            await Task.WhenAll(
                CardsContainer.FadeTo(1, 300, Easing.CubicOut),
                CardsContainer.TranslateTo(0, 0, 420, Easing.CubicOut));
        }
        finally
        {
            // Whatever happened, never leave the cards hidden
            _isTransitioning = false;
            CardsContainer.Opacity = 1;
            CardsContainer.TranslationX = 0;
            ResetCards();
            UpdateCardsEffect();
        }
    }

    private bool _isTransitioning;

    private async Task ScrollToCardAsync(int index)
    {
        int count = CardsContainer.Children.Count;
        double scrollMax = Math.Max(0, CarouselScroll.ContentSize.Width - CarouselScroll.Width);
        double percent = count > 1 ? 1.0 - (double)Math.Clamp(index, 0, count - 1) / (count - 1) : 0;

        // The timeout covers a scroll that never reports completion
        await Task.WhenAny(CarouselScroll.ScrollToAsync(percent * scrollMax, 0, false), Task.Delay(400));
    }

    /// <summary>Full size and fully visible (UpdateCardsEffect then dims the side cards).</summary>
    private void ResetCards()
    {
        foreach (var card in CardsContainer.Children.OfType<VisualElement>())
        {
            card.Scale = 1;
            card.Opacity = 1;
            card.TranslationY = 0;
        }
    }

    private void OnCardsChanged()
    {
        if (_isTransitioning) return;

        ResetCards();
        UpdateCardsEffect();
        _snapTimer?.Stop();
        _snapTimer?.Start();
    }

    // ---- "More dishes below" chip ----

    private void OnDishesScrolled(object sender, ScrolledEventArgs e) => UpdateMoreChip((ScrollView)sender);

    // Raised by the ScrollView and by the list inside it
    private void OnDishesResized(object sender, EventArgs e)
    {
        var scroll = sender as ScrollView ?? (sender as Element)?.Parent as ScrollView;
        if (scroll != null) Dispatcher.Dispatch(() => UpdateMoreChip(scroll));
    }

    /// <summary>Shows how many dishes are still (partly) below the visible area.</summary>
    private static void UpdateMoreChip(ScrollView scroll)
    {
        if (scroll.Parent is not Grid grid || scroll.Content is not Layout list) return;
        if (grid.Children.OfType<Border>().FirstOrDefault() is not { Content: Layout content } chip) return;
        if (content.Children.OfType<Label>().FirstOrDefault() is not { } label) return;

        double visibleBottom = scroll.ScrollY + scroll.Height;
        int hidden = scroll.Height > 0
            ? list.Children.OfType<VisualElement>().Count(dish => dish.Frame.Bottom > visibleBottom + 8)
            : 0;

        label.Text = hidden == 1 ? "עוד מתכון אחד" : $"עוד {hidden} מתכונים";
        chip.IsVisible = hidden > 0;
    }

    private async void OnMoreTapped(object sender, TappedEventArgs e)
    {
        if ((sender as Element)?.Parent is Grid grid && grid.Children.OfType<ScrollView>().FirstOrDefault() is { } scroll)
            await scroll.ScrollToAsync(0, scroll.ScrollY + scroll.Height * 0.7, true);
    }

    private void UpdateDots()
    {
        int count = DotsContainer.Children.Count;
        DotsContainer.IsVisible = count > 1;

        int active = ActiveIndex();
        Application.Current.Resources.TryGetValue("RolePrimary", out var primary);
        Application.Current.Resources.TryGetValue("RoleOutline", out var outline);

        int i = 0;
        foreach (var child in DotsContainer.Children.OfType<VisualElement>())
        {
            bool isActive = i == active;
            child.WidthRequest = isActive ? 18 : 7;
            child.BackgroundColor = (isActive ? primary : outline) as Color;
            i++;
        }
    }

    private int ActiveIndex()
    {
        int count = CardsContainer.Children.Count;
        double scrollMax = CarouselScroll.ContentSize.Width - CarouselScroll.Width;

        if (count <= 1 || scrollMax <= 0) return 0;

        double scrollX = Math.Clamp(CarouselScroll.ScrollX, 0, scrollMax);
        return (int)Math.Round((1.0 - scrollX / scrollMax) * (count - 1));
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width > 0)
        {
            // Calculate dynamic padding to ensure the first and last cards 
            // can reach the exact center of the screen
            double sidePadding = (width - CardWidth) / 2;
            if (sidePadding < 0) sidePadding = 0;

            CardsContainer.Padding = new Thickness(sidePadding, 20, sidePadding, 30);

            UpdateCardsEffect();
        }
    }

    public async Task ScrollToStartAsync()
    {
        await Task.Delay(150);

        if (CarouselScroll.ContentSize.Width > 0)
        {
            double fullWidth = CarouselScroll.ContentSize.Width;

            // Scroll to the far right (start position for RTL layout) without animation
            await CarouselScroll.ScrollToAsync(fullWidth, 0, animated: false);

            UpdateCardsEffect();
        }
    }

    private void OnScroll(object sender, ScrolledEventArgs e)
    {
        if (!_isLoaded) return;

        // Record the exact time of the scroll to prevent premature snapping
        _lastScrollTime = DateTime.Now;

        UpdateCardsEffect();

        // Restart the timer on every scroll event
        _snapTimer.Stop();
        _snapTimer.Start();
    }

    private void UpdateCardsEffect()
    {
        // While a finished card is animating out, scroll events must not reset opacity / scale
        if (_isTransitioning) return;

        UpdateDots();

        int count = CardsContainer.Children.Count;

        if (count == 0 || CarouselScroll.ContentSize.Width <= 0)
            return;

        double scrollMax = CarouselScroll.ContentSize.Width - CarouselScroll.Width;

        if (scrollMax <= 0)
            return;

        double scrollX = Math.Clamp(CarouselScroll.ScrollX, 0, scrollMax);

        // Calculate scroll percentage (0.0 to 1.0)
        double scrollPercent = scrollX / scrollMax;

        // Calculate which card index should currently be the active (centered) one
        double activeIndexFloat = (1.0 - scrollPercent) * (count - 1);

        int i = 0;

        foreach (var view in CardsContainer.Children)
        {
            if (view is VisualElement card)
            {
                // Calculate distance from the active center
                double distance = Math.Abs(i - activeIndexFloat);
                double normalizedDistance = Math.Clamp(distance, 0, 1);

                // Apply scale and opacity based on distance (centered is 1.0, sides are smaller/faded)
                double scale = 1.0 - (normalizedDistance * 0.20);
                double opacity = 1.0 - (normalizedDistance * 0.50);

                card.Scale = scale;
                card.Opacity = opacity;

                i++;
            }
            else if (view is Layout layout)
            {
                // If the child is a layout, apply the effect to its children instead of the layout itself.
                foreach (var childView in layout.Children)
                {
                    if (childView is VisualElement cardInLayout)
                    {
                        // This part of the loop seems unused in the current architecture but
                        // is kept from previous versions just in case.
                        double distance = Math.Abs(i - activeIndexFloat);
                        double normalizedDistance = Math.Clamp(distance, 0, 1);
                        double scale = 1.0 - (normalizedDistance * 0.20);
                        double opacity = 1.0 - (normalizedDistance * 0.50);
                        cardInLayout.Scale = scale;
                        cardInLayout.Opacity = opacity;
                    }
                }
                i++;
            }
        }
    }

    private async void OnSnapTimerTick(object sender, EventArgs e)
    {
        _snapTimer.Stop();

        // 🔥 CRITICAL: Do not snap while still scrolling (Momentum/Fling check)
        // Ensure at least 200ms have passed since the last actual scroll movement
        if ((DateTime.Now - _lastScrollTime).TotalMilliseconds < 200)
        {
            return;
        }

        if (_isSnapping) return;

        _isSnapping = true;

        try
        {
            int count = CardsContainer.Children.Count;

            if (count <= 1)
                return;

            double scrollMax = CarouselScroll.ContentSize.Width - CarouselScroll.Width;

            if (scrollMax <= 0)
                return;

            double scrollX = Math.Clamp(CarouselScroll.ScrollX, 0, scrollMax);
            double scrollPercent = scrollX / scrollMax;
            double activeIndexFloat = (1.0 - scrollPercent) * (count - 1);

            // Find the closest whole index to snap to
            int targetIndex = (int)Math.Round(activeIndexFloat);
            targetIndex = Math.Clamp(targetIndex, 0, count - 1);

            // Calculate the exact scroll position needed for the target card
            double targetScrollPercent = 1.0 - (targetIndex / (double)(count - 1));
            double targetScrollX = targetScrollPercent * scrollMax;

            // Only animate if the distance is significant enough (prevents micro-jitters)
            if (Math.Abs(CarouselScroll.ScrollX - targetScrollX) > 5)
            {
                // Scroll to target, keeping the Y axis at its current state
                await CarouselScroll.ScrollToAsync(targetScrollX, CarouselScroll.ScrollY, animated: true);

                // Wait for the animation to complete
                await Task.Delay(250);
            }
        }
        finally
        {
            _isSnapping = false;
        }
    }
}