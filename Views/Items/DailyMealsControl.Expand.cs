using Microsoft.Maui.Controls;
using Recipe_book.ViewModels;
using System;
using System.Linq;

namespace Recipe_book.Views.Items;

// The dishes area of a meal card: fixed height while collapsed (so all cards match), and a "N more" strip
// that opens the card to its full height instead of scrolling inside it.
public partial class DailyMealsControl
{
    // 400 (card) - 12 - 16 (padding) - 44 (header) - 44 (button) - 2 * 10 (spacing). Keep in step with DailyMealsControl.xaml
    private const double CollapsedAreaHeight = 264;
    private const double StripHeight = 40;
    private const string AreaAnimation = "DishArea";

    // Raised by the dish list and by every dish row, so the strip follows added / ticked dishes
    private void OnDishListSizeChanged(object sender, EventArgs e)
    {
        var area = FindDishArea(sender as Element);
        if (area != null) Dispatcher.Dispatch(() => UpdateDishArea(area, animate: false));
    }

    private void OnMoreTapped(object sender, TappedEventArgs e)
    {
        var area = FindDishArea(sender as Element);
        if (area?.Children.FirstOrDefault() is not Layout { BindingContext: MealGroup group }) return;

        group.IsCardExpanded = !group.IsCardExpanded;
        UpdateDishArea(area, animate: true);
    }

    private static Grid FindDishArea(Element element)
    {
        while (element != null && !(element is Grid { StyleId: "DishArea" }))
            element = element.Parent;

        return element as Grid;
    }

    private static void UpdateDishArea(Grid area, bool animate)
    {
        if (area.Width <= 0 || area.Children.Count < 2) return;
        if (area.Children[0] is not Layout list || area.Children[1] is not Border strip) return;
        if (list.BindingContext is not MealGroup group) return;

        // Measured one by one, so the result does not depend on how much of the list is on screen
        var rows = list.Children.OfType<IView>().Select(row => row.Measure(area.Width, double.PositiveInfinity).Height).ToList();
        double natural = rows.Sum();

        bool overflow = natural > CollapsedAreaHeight + 1;
        if (!overflow) group.IsCardExpanded = false;

        bool expanded = group.IsCardExpanded;
        double target = expanded ? natural + StripHeight : CollapsedAreaHeight;

        // Dishes that are cut off by the strip
        int hidden = 0;
        double bottom = 0;
        foreach (double height in rows)
        {
            bottom += height;
            if (bottom > CollapsedAreaHeight - StripHeight + 1) hidden++;
        }

        strip.IsVisible = overflow;
        if (strip.Content is Border { Content: HorizontalStackLayout content })
        {
            if (content.Children.OfType<Label>().FirstOrDefault() is { } label)
                label.Text = expanded ? "הצג פחות" : hidden == 1 ? "עוד מתכון אחד" : $"עוד {hidden} מתכונים";

            if (content.Children.OfType<Image>().FirstOrDefault() is { } arrow)
                arrow.Rotation = expanded ? 180 : 0;
        }

        double current = area.HeightRequest;
        if (Math.Abs(current - target) < 0.5) return;

        area.AbortAnimation(AreaAnimation);

        if (!animate)
        {
            area.HeightRequest = target;
            return;
        }

        new Animation(t => area.HeightRequest = current + (target - current) * t)
            .Commit(area, AreaAnimation, 16, 300, Easing.CubicOut);
    }
}
