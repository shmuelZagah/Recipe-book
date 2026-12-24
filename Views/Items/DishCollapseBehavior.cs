using Microsoft.Maui.Controls;
using Recipe_book.ViewModels;
using System;
using System.ComponentModel;
using System.Linq;

namespace Recipe_book.Views.Items;

/// <summary>
/// Animates a dish row on the home card: when the dish is done the picture shrinks away and the row
/// gets lower, leaving the name and the tick. Un-ticking brings everything back.
/// Expects the Border's content to be a Grid whose first child is the picture.
/// </summary>
public class DishCollapseBehavior : Behavior<Border>
{
    private const double ExpandedHeight = 74;
    private const double CollapsedHeight = 44;
    private const double ImageSize = 56;
    private const double Gap = 12;
    private const string AnimationName = "DishCollapse";

    private Border _border;
    private ScheduledMealDisplay _dish;

    protected override void OnAttachedTo(Border border)
    {
        base.OnAttachedTo(border);
        _border = border;
        border.BindingContextChanged += OnBindingContextChanged;
        Track(border.BindingContext as ScheduledMealDisplay);
    }

    protected override void OnDetachingFrom(Border border)
    {
        border.BindingContextChanged -= OnBindingContextChanged;
        border.AbortAnimation(AnimationName);
        Track(null);
        _border = null;
        base.OnDetachingFrom(border);
    }

    private void OnBindingContextChanged(object sender, EventArgs e) => Track(_border?.BindingContext as ScheduledMealDisplay);

    private void Track(ScheduledMealDisplay dish)
    {
        if (_dish != null) _dish.PropertyChanged -= OnDishChanged;

        _dish = dish;
        if (_dish == null) return;

        _dish.PropertyChanged += OnDishChanged;
        Apply(_dish.IsDone, animated: false); // a row that is already done starts collapsed
    }

    private void OnDishChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScheduledMealDisplay.IsDone))
            Apply(_dish.IsDone, animated: true);
    }

    private void Apply(bool done, bool animated)
    {
        if (_border?.Content is not Grid grid || grid.Children.FirstOrDefault() is not VisualElement image) return;

        double height = done ? CollapsedHeight : ExpandedHeight;
        double size = done ? 0 : ImageSize;
        double gap = done ? 0 : Gap;
        double opacity = done ? 0 : 1;

        _border.AbortAnimation(AnimationName);

        if (!animated)
        {
            Set(grid, image, height, size, gap, opacity);
            image.IsVisible = !done;
            return;
        }

        double h0 = From(_border.HeightRequest, done ? ExpandedHeight : CollapsedHeight);
        double s0 = From(image.WidthRequest, done ? ImageSize : 0);
        double g0 = grid.ColumnSpacing;
        double o0 = image.Opacity;

        image.IsVisible = true;

        new Animation(t => Set(grid, image,
                h0 + (height - h0) * t,
                s0 + (size - s0) * t,
                g0 + (gap - g0) * t,
                o0 + (opacity - o0) * t))
            .Commit(_border, AnimationName, 16, 240, Easing.CubicInOut, (_, _) => image.IsVisible = !done);
    }

    private static double From(double current, double fallback) => current < 0 ? fallback : current;

    private void Set(Grid grid, VisualElement image, double height, double size, double gap, double opacity)
    {
        _border.HeightRequest = height;
        image.WidthRequest = size;
        image.HeightRequest = size; // a picture that is still 56 high would keep the whole row tall
        image.Opacity = opacity;
        grid.ColumnSpacing = gap;
    }
}
