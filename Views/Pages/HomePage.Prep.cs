using Recipe_book.Models.Recipes;
using Recipe_book.ViewModels;

namespace Recipe_book.Views.Pages;

// Motion for the "prep ahead" list on the home page, in its own file:
// the section grows / shrinks smoothly, a new task slides in at the top, and rows that change place glide there.
public partial class HomePage
{
    private readonly Dictionary<int, int> _prepRows = new(); // task id -> row index on screen
    private bool _prepShown;
    private bool _prepInitialised;
    private bool _prepBusy;
    private bool _prepDirty;

    private async Task UpdatePrepAsync()
    {
        // Changes that arrive during an animation are applied right after it
        if (_prepBusy) { _prepDirty = true; return; }

        _prepBusy = true;
        try
        {
            do
            {
                _prepDirty = false;
                await ApplyPrepAsync();
            }
            while (_prepDirty);
        }
        finally { _prepBusy = false; }
    }

    private async Task ApplyPrepAsync()
    {
        bool show = _vm.HasDuePrepTasks;

        // The first time there is nothing to animate: just show the current state
        if (!_prepInitialised)
        {
            _prepInitialised = true;
            _prepShown = show;
            PrepSection.IsVisible = show;
            RememberPrepRows();
            return;
        }

        if (show && !_prepShown)
        {
            PrepSection.IsVisible = true;
            PrepSection.Opacity = 0;
            await Task.Delay(30); // let the rows be built
            await AnimateSectionAsync(0, MeasurePrep(), 0, 1);
            PrepSection.HeightRequest = -1;
            RememberPrepRows();
        }
        else if (!show && _prepShown)
        {
            await AnimateSectionAsync(PrepSection.Height, 0, 1, 0);
            PrepSection.IsVisible = false;
            PrepSection.HeightRequest = -1;
            PrepSection.Opacity = 1;
            _prepRows.Clear();
        }
        else if (show)
        {
            await AnimatePrepRowsAsync();
        }

        _prepShown = show;
    }

    private async Task AnimatePrepRowsAsync()
    {
        double oldHeight = PrepSection.Height;
        await Task.Delay(30); // let the list rebuild

        var rows = PrepList.Children.OfType<VisualElement>().Where(r => r.BindingContext is MealPrepTask).ToList();
        double rowHeight = rows.Count > 0 && rows[0].Height > 0 ? rows[0].Height : 44;
        var motions = new List<Task>();

        for (int i = 0; i < rows.Count; i++)
        {
            var task = (MealPrepTask)rows[i].BindingContext;

            if (!_prepRows.TryGetValue(task.Id, out int before))
            {
                motions.Add(ArriveAsync(rows[i]));
            }
            else if (before != i)
            {
                rows[i].TranslationY = (before - i) * rowHeight;
                motions.Add(rows[i].TranslateTo(0, 0, 320, Easing.CubicOut));
            }
        }

        // The section grows / shrinks to its new height instead of jumping
        double newHeight = MeasurePrep();
        if (oldHeight > 0 && Math.Abs(newHeight - oldHeight) > 1)
            motions.Add(AnimateSectionAsync(oldHeight, newHeight, 1, 1));

        await Task.WhenAll(motions);
        PrepSection.HeightRequest = -1;
        RememberPrepRows();
    }

    /// <summary>A new task slides down from above and its background fades out slowly, so it gets noticed.</summary>
    private static async Task ArriveAsync(VisualElement row)
    {
        Application.Current.Resources.TryGetValue("RoleSurfaceAlt", out var highlight);
        var color = highlight as Color ?? Colors.Transparent;

        row.Opacity = 0;
        row.TranslationY = -14;
        row.BackgroundColor = color;

        await Task.WhenAll(row.FadeTo(1, 300, Easing.CubicOut), row.TranslateTo(0, 0, 300, Easing.CubicOut));

        new Animation(t => row.BackgroundColor = color.WithAlpha((float)(1 - t)))
            .Commit(row, "PrepHighlight", 16, 1200, Easing.Linear);
    }

    private double MeasurePrep()
    {
        double width = PrepSection.Width > 0 ? PrepSection.Width : Math.Max(0, Width - 40);
        return ((IView)PrepSection).Measure(width, double.PositiveInfinity).Height;
    }

    private Task AnimateSectionAsync(double fromHeight, double toHeight, double fromOpacity, double toOpacity)
    {
        var done = new TaskCompletionSource();

        new Animation(t =>
            {
                PrepSection.HeightRequest = fromHeight + (toHeight - fromHeight) * t;
                PrepSection.Opacity = fromOpacity + (toOpacity - fromOpacity) * t;
            })
            .Commit(PrepSection, "PrepSection", 16, 320, Easing.CubicOut, (_, _) => done.TrySetResult());

        return done.Task;
    }

    private void RememberPrepRows()
    {
        _prepRows.Clear();
        int i = 0;
        foreach (var task in _vm.DuePrepTasks) _prepRows[task.Id] = i++;
    }
}
