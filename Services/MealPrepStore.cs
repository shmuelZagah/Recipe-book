using Recipe_book.Models.Recipes;
using SQLite;

namespace Recipe_book.Services;

/// <summary>
/// Storage for meal prep tasks. Uses its own connection to the app database file,
/// so RecipesDatabase does not need to change.
/// </summary>
public sealed class MealPrepStore
{
    public static MealPrepStore Instance { get; } = new();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private SQLiteAsyncConnection _db;

    private async Task<SQLiteAsyncConnection> DbAsync()
    {
        if (_db != null) return _db;

        await _gate.WaitAsync();
        try
        {
            if (_db == null)
            {
                var db = new SQLiteAsyncConnection(Path.Combine(FileSystem.AppDataDirectory, "MyRecipes.db3"));
                await db.CreateTableAsync<MealPrepTask>();
                _db = db;
            }
            return _db;
        }
        finally { _gate.Release(); }
    }

    public async Task<List<MealPrepTask>> GetForMealAsync(DateTime date, string mealType)
    {
        var db = await DbAsync();
        date = date.Date;
        var tasks = await db.Table<MealPrepTask>().Where(t => t.Date == date && t.MealType == mealType).ToListAsync();
        return tasks.OrderBy(t => t.AlertTime).ToList();
    }

    /// <summary>Today's tasks (also crossed-out ones) whose alert hour has arrived.</summary>
    public async Task<List<MealPrepTask>> GetDueAsync(DateTime now)
    {
        var db = await DbAsync();
        var today = now.Date;
        var tasks = await db.Table<MealPrepTask>().Where(t => t.Date == today).ToListAsync();
        return tasks.Where(t => t.AlertTime <= now.TimeOfDay).OrderBy(t => t.AlertTime).ThenBy(t => t.Id).ToList();
    }

    /// <summary>The next alert hour later today, or null when nothing else is waiting.</summary>
    public async Task<TimeSpan?> GetNextAlertAsync(DateTime now)
    {
        var db = await DbAsync();
        var today = now.Date;
        var tasks = await db.Table<MealPrepTask>().Where(t => t.Date == today).ToListAsync();
        return tasks.Where(t => t.AlertTime > now.TimeOfDay).Min(t => (TimeSpan?)t.AlertTime);
    }

    public async Task RenameMealAsync(DateTime date, string oldName, string newName)
    {
        foreach (var task in await GetForMealAsync(date, oldName))
        {
            task.MealType = newName;
            await UpdateAsync(task);
        }
    }

    public async Task AddAsync(MealPrepTask task) => await (await DbAsync()).InsertAsync(task);
    public async Task UpdateAsync(MealPrepTask task) => await (await DbAsync()).UpdateAsync(task);
    public async Task DeleteAsync(MealPrepTask task) => await (await DbAsync()).DeleteAsync(task);
}
