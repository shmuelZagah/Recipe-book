using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Maui.Controls;
using Recipe_book.Models.Recipes;
using Recipe_book.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;


namespace Recipe_book.ViewModels;

/// <summary>
/// ViewModel for the main dashboard, displaying unused recipes, and today's schedule.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly RecipesDatabase _database;
    private List<Recipe> _allRecipesCache = new();

    //--------------
    #region Properties
    //--------------

    [ObservableProperty]
    private string searchQuery;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchQuery);

    public ObservableCollection<Recipe> Recipes { get; } = new();

    public ObservableCollection<Recipe> DidntUsedForLongTime { get; } = new();
    public ObservableCollection<MealGroup> TodayMeals { get; } = new();

    #endregion
    //--------------

    public MainViewModel(RecipesDatabase database)
    {
        _database = database;

        WeakReferenceMessenger.Default.Register<string>(this, async (r, m) =>
        {
            if (m == "RecipesChanged" || m == "RefreshRecipes")
            {
                await LoadRecipesCommand.ExecuteAsync(null);
            }
            else if (m == "ScheduleChanged" || m == "MealDoneChanged")
            {
                if (_notifyingSelf)
                {
                    // Own tick: the cards are already up to date; only the prep list may change
                    await Task.Delay(400); // let the animation finish first
                    await LoadDuePrepTasksAsync();
                }
                else await LoadTodayScheduleAsync();
            }
            else if (m == "AppResumed")
            {
                await LoadTodayScheduleAsync();
                await CheckMissedMealsAsync();
            }
            else if (m == "PrepTasksChanged")
            {
                await LoadDuePrepTasksAsync();
            }
        });

        // The recipe picker waits for this reply, so the wait happens on the picker page and not on the home page.
        WeakReferenceMessenger.Default.Register<ScheduleRefreshRequest>(this, (r, m) => m.Reply(RefreshTodayAsync()));
    }

    //--------------
    #region Logic & Initialization
    //--------------

    partial void OnSearchQueryChanged(string value)
    {
        OnPropertyChanged(nameof(IsSearching));
        FilterRecipes();
    }

    private void FilterRecipes()
    {
        Recipes.Clear();

        var filtered = string.IsNullOrWhiteSpace(SearchQuery)
            ? _allRecipesCache
            : _allRecipesCache.Where(r => r.Title.Contains(SearchQuery)).ToList();

        foreach (var recipe in filtered)
        {
            Recipes.Add(recipe);
        }
    }

    private async Task LoadTodayScheduleAsync()
    {
        DateTime today = DateTime.Today;

        // The two queries are independent: run them together.
        var categoriesTask = _database.GetMealCategoriesAsync(today);
        var mealsTask = _database.GetScheduledMealsAsync(today, today.AddDays(1));
        await Task.WhenAll(categoriesTask, mealsTask);

        var customCategories = categoriesTask.Result;
        var mealsToday = mealsTask.Result.Where(m => m.Date.Date == today).ToList();

        List<MealGroup> groups = new();

        if (customCategories.Any())
        {
            foreach (var cat in customCategories)
            {
                groups.Add(new MealGroup { GroupName = cat.GroupName, Date = today, IsExpanded = true });
            }
        }
        else
        {
            groups.Add(new MealGroup { GroupName = "בוקר", Date = today, IsExpanded = true });
            groups.Add(new MealGroup { GroupName = "צהריים", Date = today, IsExpanded = true });
            groups.Add(new MealGroup { GroupName = "ערב", Date = today, IsExpanded = true });
        }

        // Recipes are already in memory: no database query per dish.
        var recipesById = (_allRecipesCache ?? new List<Recipe>())
            .GroupBy(r => r.Id)
            .ToDictionary(g => g.Key, g => g.First());

        foreach (var scheduledMeal in mealsToday)
        {
            if (!recipesById.TryGetValue(scheduledMeal.RecipeId, out var fullRecipe))
                fullRecipe = await _database.GetRecipeAsync(scheduledMeal.RecipeId);

            if (fullRecipe != null)
            {
                var targetGroup = groups.FirstOrDefault(g => g.GroupName == scheduledMeal.MealType);
                if (targetGroup == null)
                {
                    targetGroup = new MealGroup { GroupName = scheduledMeal.MealType, Date = today, IsExpanded = true };
                    groups.Add(targetGroup);
                }

                targetGroup.Meals.Add(new ScheduledMealDisplay
                {
                    MealRecord = scheduledMeal,
                    RecipeDetails = fullRecipe
                });
            }
        }

        // Finished meals stay hidden. If nothing visible changed, leave the cards alone (no flicker).
        // An empty meal whose time has passed is not shown any more (it can be filled again from the meals page).
        DateTime now = DateTime.Now;
        var visible = groups.Where(g => !g.IsFinished && !(g.IsEmpty && g.Date.Date + g.Time <= now)).ToList();
        if (Signature(visible) != Signature(TodayMeals))
        {
            TodayMeals.Clear();
            foreach (var g in visible)
            {
                TodayMeals.Add(g);
            }
        }

        await LoadDuePrepTasksAsync();
    }

    /// <summary>Describes what the cards show, so an unchanged reload can be skipped.</summary>
    private static string Signature(IEnumerable<MealGroup> groups) =>
        string.Join("|", groups.Select(g => $"{g.GroupName}@{g.TimeText}:" +
            string.Join(",", g.Meals.Select(m =>
                $"{m.MealRecord.Id}{(m.IsDone ? 'd' : 'n')}{m.RecipeDetails.Title}{m.RecipeDetails.PrepTime}{m.RecipeDetails.DisplayImage}"))));

    #endregion
    //--------------

    //--------------
    #region Commands
    //--------------

    [RelayCommand]
    public async Task LoadRecipesAsync()
    {
        _allRecipesCache = await _database.GetRecipesAsync();

        DidntUsedForLongTime.Clear();

        var allRecipesByUsed = from r in _allRecipesCache
                               orderby r.LastCookedDate ascending
                               select r;

        int i = 0, n = 5;
        foreach (var recipe in allRecipesByUsed)
        {
            if (i < n)
            {
                DidntUsedForLongTime.Add(recipe);
                i++;
            }
        }

        FilterRecipes();
        await LoadTodayScheduleAsync();
    }

    [RelayCommand]
    public async Task DeleteRecipeAsync(Recipe recipe)
    {
        if (recipe == null) return;

        await _database.DeleteRecipeAsync(recipe);
        _allRecipesCache.Remove(recipe);

        DidntUsedForLongTime.Remove(recipe);

        FilterRecipes();
    }

    [RelayCommand]
    public async Task AddRecipeAsync()
    {
        await Shell.Current.GoToAsync(nameof(Views.SubPages.RecipeEditorPage));
    }

    [RelayCommand]
    public async Task OpenRecipeAsync(Recipe recipe)
    {
        if (recipe == null) return;

        var navigationParameter = new Dictionary<string, object>
        {
            { "Recipe", recipe }
        };

        await Shell.Current.GoToAsync(nameof(Views.SubPages.RecipeViewerPage), navigationParameter);
    }

    [RelayCommand]
    public void GoToSchedule(MealGroup selectedMeal)
    {
        if (selectedMeal != null)
        {
            WeeklyScheduleViewModel.PendingTargetMeal = selectedMeal.GroupName;
        }

        Recipe_book.MainPage.SwitchTabAction?.Invoke(2);

        WeeklyScheduleViewModel.OpenPendingMealAction?.Invoke();
    }

    [RelayCommand]
    public async Task GoToShoppingListAsync()
    {
        await Shell.Current.GoToAsync("ShoppingListPage");
    }

    #endregion
    //--------------
}