using Microsoft.Maui.Controls;
using Recipe_book.ViewModels;
using System;
using System.ComponentModel;
using System.Linq;

namespace Recipe_book.Views.Items;

/// <summary>
/// Animates a dish row on the home card: when the dish is done the picture shrinks away and the row
/// gets lower by itself (its height follows the content), leaving the name and the tick.
/// Un-ticking brings everything back. Expects the picture to be the first child of the Grid.
/// </summary>
public class DishCollapseBehavior : Behavior<Grid>
{
    private const double ImageSize = 52;
    private const double Gap = 12;
    private const string AnimationName = "DishCollapse";

    private Grid _row;
    private ScheduledMealDisplay _dish;

    protected override void OnAttachedTo(Grid row)
    {
        base.OnAttachedTo(row);
        _row = row;
        row.BindingContextChanged += OnBindingContextChanged;
        Track(row.BindingContext as ScheduledMealDisplay);
    }

    protected override void OnDetachingFrom(Grid row)
    {
        row.BindingContextChanged -= OnBindingContextChanged;
        row.AbortAnimation(AnimationName);
        Track(null);
        _row = null;
        base.OnDetachingFrom(row);
    }

    private void OnBindingContextChanged(object sender, EventArgs e) => Track(_row?.BindingContext as ScheduledMealDisplay);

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
        if (_row == null || _row.Children.FirstOrDefault() is not VisualElement image) return;

        double size = done ? 0 : ImageSize;
        double gap = done ? 0 : Gap;
        double opacity = done ? 0 : 1;

        _row.AbortAnimation(AnimationName);

        if (!animated)
        {
            Set(image, size, gap, opacity);
            image.IsVisible = !done;
            return;
        }

        double s0 = image.WidthRequest < 0 ? (done ? ImageSize : 0) : image.WidthRequest;
        double g0 = _row.ColumnSpacing;
        double o0 = image.Opacity;

        image.IsVisible = true;

        new Animation(t => Set(image, s0 + (size - s0) * t, g0 + (gap - g0) * t, o0 + (opacity - o0) * t))
            .Commit(_row, AnimationName, 16, 240, Easing.CubicInOut, (_, _) => image.IsVisible = !done);
    }

    private void Set(VisualElement image, double size, double gap, double opacity)
    {
        image.WidthRequest = size;
        image.HeightRequest = size; // a picture that is still 52 high would keep the row tall
        image.Opacity = opacity;
        _row.ColumnSpacing = gap;
    }
}
