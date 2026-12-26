using Microsoft.Maui.Controls;
using Microsoft.Maui.ApplicationModel;
using Recipe_book.Models.Recipes;
using Recipe_book.ViewModels;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

#if ANDROID
using Android.Views.InputMethods;
using Android.Widget;
#endif

namespace Recipe_book.Views.SubPages;

public partial class RecipeEditorPage : ContentPage
{

    private bool _isWarmingUp = false;
    private bool _hasWarmedUp = false;

    public RecipeEditorPage(RecipeEditorViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;

        vm.PropertyChanged += Vm_PropertyChanged;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width > 0 && !_hasWarmedUp)
        {
            // Notice the minus sign: Position the steps list off-screen to the LEFT
            StepsSection.TranslationX = -width;

            CarouselContainer.MinimumHeightRequest = Math.Max(0, height - 150);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (!_hasWarmedUp && BindingContext is RecipeEditorViewModel vm)
        {
            _isWarmingUp = true;
            await Task.Delay(200);

            await LoadingCover.FadeTo(0, 250);
            LoadingCover.IsVisible = false;

            _isWarmingUp = false;
            _hasWarmedUp = true;
        }
    }

    private void Vm_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RecipeEditorViewModel.IsIngredientsMode) &&
            BindingContext is RecipeEditorViewModel vm)
        {
            OnModeChanged(vm.IsIngredientsMode);
        }
    }

    #region Carousel Transition Logic

    private async void OnModeChanged(bool isIngredients)
    {
        if (BindingContext is not RecipeEditorViewModel vm) return;

        if (!_isWarmingUp)
        {
            HideKeyboard();
        }

        double screenWidth = this.Width;

        if (isIngredients)
        {
            IngredientsSection.InputTransparent = false;
            StepsSection.InputTransparent = true;

            // Make sure ingredients start from the right before sliding in
            IngredientsSection.TranslationX = screenWidth;

            // Steps slide out to LEFT (-screenWidth), Ingredients slide in from RIGHT to center (0)
            Task t1 = StepsSection.TranslateTo(-screenWidth, 0, 300, Easing.CubicOut);
            Task t2 = IngredientsSection.TranslateTo(0, 0, 300, Easing.CubicOut);
            Task t3 = StepsSection.FadeTo(0, 200);
            Task t4 = IngredientsSection.FadeTo(1, 200);

            vm.ShowIngredientsCommand?.Execute(null);
            await Task.WhenAll(t1, t2, t3, t4);
        }
        else
        {
            StepsSection.InputTransparent = false;
            IngredientsSection.InputTransparent = true;

            // Make sure steps start from the left before sliding in
            StepsSection.TranslationX = -screenWidth;

            // Ingredients slide out to RIGHT (screenWidth), Steps slide in from LEFT to center (0)
            Task t1 = IngredientsSection.TranslateTo(screenWidth, 0, 300, Easing.CubicOut);
            Task t2 = StepsSection.TranslateTo(0, 0, 300, Easing.CubicOut);
            Task t3 = IngredientsSection.FadeTo(0, 200);
            Task t4 = StepsSection.FadeTo(1, 200);

            vm.ShowStepsCommand?.Execute(null);
            await Task.WhenAll(t1, t2, t3, t4);
        }
    }

    #endregion

    #region Floating Description Animation
    private void OnDescriptionLoaded(object sender, EventArgs e)
    {
        if (sender is Editor editor && editor.Parent?.Parent is Grid parentGrid)
        {
            var pill = parentGrid.Children.OfType<Border>().FirstOrDefault(b => b.ClassId == "TitlePill");
            if (pill != null && BindingContext is RecipeEditorViewModel vm)
            {
                if (!string.IsNullOrWhiteSpace(vm.RecipeDescription))
                {
                    pill.Opacity = 1;
                    pill.TranslationY = -12;
                    editor.Placeholder = "";
                }
            }
        }
    }



    private void OnDescriptionFocused(object sender, FocusEventArgs e)
    {
        if (sender is Editor editor && editor.Parent?.Parent is Grid parentGrid)
        {
            var pill = parentGrid.Children.OfType<Border>().FirstOrDefault(b => b.ClassId == "TitlePill");
            if (pill != null)
            {
                pill.FadeTo(1, 200, Easing.CubicOut);
                pill.TranslateTo(pill.TranslationX, -12, 200, Easing.CubicOut);
            }
            editor.Placeholder = "";
        }
    }

    private void OnDescriptionUnfocused(object sender, FocusEventArgs e)
    {
        if (sender is Editor editor && editor.Parent?.Parent is Grid parentGrid)
        {
            var pill = parentGrid.Children.OfType<Border>().FirstOrDefault(b => b.ClassId == "TitlePill");
            if (pill != null && string.IsNullOrWhiteSpace(editor.Text))
            {
                pill.FadeTo(0, 200, Easing.CubicIn);
                pill.TranslateTo(pill.TranslationX, 0, 200, Easing.CubicIn);
                editor.Placeholder = "ספר קצת על המתכון (תיאור)..."; // Not translated as it's a UI string
            }
        }
    }
    #endregion

    #region Smart Focus & Navigation

    private void HideKeyboard()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            this.Unfocus();

#if ANDROID
            var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
            var windowToken = activity?.CurrentFocus?.WindowToken ?? activity?.Window?.DecorView?.WindowToken;

            if (windowToken != null)
            {
                activity?.CurrentFocus?.ClearFocus();
                var imm = (InputMethodManager)activity.GetSystemService(Android.Content.Context.InputMethodService);
                imm?.HideSoftInputFromWindow(windowToken, HideSoftInputFlags.None);
            }
#endif
        });
    }
    #endregion

    #region Navigation

    private async void OnBackButtonClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("..");
    }

    #endregion
}
