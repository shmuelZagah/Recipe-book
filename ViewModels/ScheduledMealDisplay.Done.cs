using Recipe_book.Services;
using System;
using System.Threading.Tasks;

namespace Recipe_book.ViewModels;

public partial class ScheduledMealDisplay
{
    /// <summary>Observable wrapper over MealRecord.IsDone so the UI can fade a finished dish.</summary>
    public bool IsDone
    {
        get => MealRecord?.IsDone ?? false;
        set
        {
            if (MealRecord == null || MealRecord.IsDone == value) return;
            MealRecord.IsDone = value;
            OnPropertyChanged();
        }
    }

    public bool HasPrepTime => !string.IsNullOrWhiteSpace(RecipeDetails?.PrepTime);

    /// <summary>Marks the dish done / not done, saves it, and stamps "last cooked" on the recipe when done.</summary>
    public async Task SetDoneAsync(RecipesDatabase database, bool done)
    {
        IsDone = done;
        await database.SaveScheduledMealAsync(MealRecord);

        if (done && RecipeDetails != null)
        {
            RecipeDetails.LastCookedDate = DateTime.Now;
            await database.SaveRecipeAsync(RecipeDetails);
        }
    }
}
