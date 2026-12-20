using CommunityToolkit.Mvvm.Messaging;
using Recipe_book.Helpers;
using Recipe_book.Ingredients;
using Recipe_book.Models.Cloud;
using Recipe_book.Models.Organization;
using Recipe_book.Models.Recipes;
using Recipe_book.Models.Shopping;
using SQLite;
using System.Text.Json;

namespace Recipe_book.Services;

/// <summary>
/// The central local database service using SQLite.
/// Handles all CRUD operations, many-to-many relationships, initial data seeding, and cloud syncing tasks.
/// </summary>
public class RecipesDatabase
{
    private SQLiteAsyncConnection Database;
    private FirestoreService _firestoreService = new FirestoreService();
    private Task _initTask;
    private readonly object _initLock = new();

    //--------------
    #region Constructor & Initialization
    //--------------

    public RecipesDatabase()
    {
        if (Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
        {
            _ = Task.Run(async () => await ProcessPendingDeletionsAsync());
            _ = Task.Run(async () => await ProcessExpiredSharedFoldersAsync());
            _ = Task.Run(async () => await ProcessExpiredSharedListsAsync());
        }

        Connectivity.Current.ConnectivityChanged += (s, e) =>
        {
            if (e.NetworkAccess == NetworkAccess.Internet)
            {
                System.Diagnostics.Debug.WriteLine("Internet is BACK! Waking up the Garbage Collector...");
                _ = Task.Run(async () => await ProcessPendingDeletionsAsync());
                _ = Task.Run(async () => await ProcessExpiredSharedFoldersAsync());
                _ = Task.Run(async () => await ProcessExpiredSharedListsAsync());
            }
        };
    }

    private async Task Init()
    {
        if (_initTask == null)
        {
            lock (_initLock)
            {
                if (_initTask == null)
                {
                    _initTask = InitializeDatabaseAsync();
                }
            }
        }

        await _initTask;
    }

    private async Task InitializeDatabaseAsync()
    {
        string dbPath = Path.Combine(FileSystem.AppDataDirectory, "MyRecipes.db3");
        Database = new SQLiteAsyncConnection(dbPath);

        // --- Core: Recipes & Ingredients ---
        await Database.CreateTableAsync<Recipe>();
        await Database.CreateTableAsync<Ingredient>();
        await Database.CreateTableAsync<RecipeStep>();

        // --- Organization: Folders & Mapping ---
        await Database.CreateTableAsync<RecipeFolder>();
        await Database.CreateTableAsync<RecipeFolderMapping>();

        // --- Meal Planner ---
        await Database.CreateTableAsync<ScheduledMeal>();
        await Database.CreateTableAsync<DailyMealCategory>();

        // --- Shopping Lists & Conversions ---
        await Database.CreateTableAsync<SavedShoppingList>();
        await Database.CreateTableAsync<SavedShoppingListItem>();
        await Database.CreateTableAsync<IngredientConversion>();
        await Database.CreateTableAsync<AbstractShoppingList>();
        await Database.CreateTableAsync<AbstractShoppingListItem>();
        await Database.CreateTableAsync<UserDictionary>();
        await Database.CreateTableAsync<LearnedForm>();

        // --- Cloud & Garbage Collection ---
        await Database.CreateTableAsync<PendingCloudDeletion>();
        await Database.CreateTableAsync<PendingSharedFolderDeletion>();
        await Database.CreateTableAsync<PendingSharedListDeletion>();

        if (Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
        {
            _ = Task.Run(async () => await ProcessPendingDeletionsAsync());
        }

        await MigrateCategoriesAsync();
        await SeedIngredientsFromJsonAsync();
        await FixUnitSpellingAsync();
        await LoadLexiconAsync();
    }
    #endregion
    //--------------


    //--------------
    #region Background Tasks & Garbage Collection (Cloud)
    //--------------

    /// <summary>
    /// Background worker that checks the queue and attempts to delete orphaned cloud records (Recipes & Images).
    /// </summary>
    private async Task ProcessPendingDeletionsAsync()
    {
        try
        {
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
                return;

            await Init();

            var pendingItems = await Database.Table<PendingCloudDeletion>().ToListAsync();

            System.Diagnostics.Debug.WriteLine($"[TEST-2] Garbage Collector woke up! Found {pendingItems.Count} items in the Pending Queue.");

            if (!pendingItems.Any()) return;

            foreach (var item in pendingItems)
            {
                bool textDeleted = true;
                bool imageDeleted = true;

                if (!string.IsNullOrEmpty(item.CloudImagePath))
                    imageDeleted = await _firestoreService.DeleteImageFromCloudAsync(item.CloudImagePath);

                if (!string.IsNullOrEmpty(item.CloudId))
                    textDeleted = await _firestoreService.DeleteRecipeFromCloudAsync(item.CloudId);

                // If both succeeded, we can safely remove this item from the queue
                if (textDeleted && imageDeleted)
                {
                    await Database.DeleteAsync(item);
                }
                else
                {
                    // Partial success: update the record so we only retry what failed next time
                    item.CloudId = !textDeleted ? item.CloudId : null;
                    item.CloudImagePath = !imageDeleted ? item.CloudImagePath : null;
                    await Database.UpdateAsync(item);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error processing pending deletions: {ex.Message}");
        }
    }

    /// <summary>
    /// Processes the dedicated Shared Folders TTL queue.
    /// Uses O(1) checking: If the oldest item hasn't expired, it exits immediately.
    /// </summary>
    private async Task ProcessExpiredSharedFoldersAsync()
    {
        try
        {
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;
            await Init();

            // O(1) CHECK: Get ONLY the oldest item in the queue
            var oldestItem = await Database.Table<PendingSharedFolderDeletion>()
                                           .OrderBy(x => x.ExpiresAt)
                                           .FirstOrDefaultAsync();

            if (oldestItem == null) return; // Queue is empty

            // The Magic: If the oldest item hasn't expired, NONE of the items after it have. Exit!
            if (DateTime.UtcNow < oldestItem.ExpiresAt)
            {
                System.Diagnostics.Debug.WriteLine("Folder GC: Oldest item still valid. Exiting early (O(1)).");
                return;
            }

            // If we reached here, there is AT LEAST ONE expired item. Let's fetch all expired ones and delete them.
            var expiredItems = await Database.Table<PendingSharedFolderDeletion>()
                                             .Where(x => x.ExpiresAt <= DateTime.UtcNow)
                                             .ToListAsync();

            foreach (var item in expiredItems)
            {
                bool folderDeleted = await _firestoreService.DeleteSharedFolderFromCloudAsync(item.SharedFolderId);

                if (folderDeleted)
                {
                    await Database.DeleteAsync(item);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error processing expired folders: {ex.Message}");
        }
    }

    /// <summary>
    /// Adds a shared folder to the dedicated TTL queue.
    /// </summary>
    public async Task RegisterSharedFolderForDeletionAsync(string cloudId, DateTime expirationDate)
    {
        await Init();
        await Database.InsertAsync(new PendingSharedFolderDeletion
        {
            SharedFolderId = cloudId,
            ExpiresAt = expirationDate
        });
    }

    #endregion
    //--------------


    //--------------
    #region Recipe CRUD
    //--------------
    public async Task<List<Recipe>> GetRecipesAsync()
    {
        await Init();
        return await Database.Table<Recipe>().ToListAsync();
    }

    public async Task<Recipe> GetRecipeAsync(int id)
    {
        await Init();
        return await Database.Table<Recipe>().Where(i => i.Id == id).FirstOrDefaultAsync();
    }

    public async Task<int> SaveRecipeAsync(Recipe item)
    {
        await Init();
        if (item.Id != 0)
            return await Database.UpdateAsync(item);
        else
            return await Database.InsertAsync(item);
    }

    /// <summary>
    /// Performs an offline-first cascading delete. 
    /// Removes the local recipe immediately, adds cloud IDs to a queue, 
    /// and triggers the background cleaner to clear the cloud.
    /// </summary>
    public async Task DeleteRecipeAsync(Recipe recipe)
    {
        await Init();

        // 1. Delete associated local records
        var ingredients = await Database.Table<Ingredient>().Where(i => i.RecipeId == recipe.Id).ToListAsync();
        foreach (var ing in ingredients) { await Database.DeleteAsync(ing); }

        var steps = await Database.Table<RecipeStep>().Where(s => s.RecipeId == recipe.Id).ToListAsync();
        foreach (var step in steps) { await Database.DeleteAsync(step); }

        var scheduledMeals = await Database.Table<ScheduledMeal>().Where(m => m.RecipeId == recipe.Id).ToListAsync();
        foreach (var meal in scheduledMeals) { await Database.DeleteAsync(meal); }

        // 2. Capture Cloud Data BEFORE deleting the local recipe
        string cloudIdToDelete = recipe.CloudId;
        string cloudImageToDelete = recipe.CloudImagePath;

        // 3. Delete the local SQLite recipe (UI reacts immediately)
        await Database.DeleteAsync(recipe);

        // 4. Save to the pending queue FIRST, before attempting cloud deletion
        if (!string.IsNullOrEmpty(cloudIdToDelete) || !string.IsNullOrEmpty(cloudImageToDelete))
        {
            await Database.InsertAsync(new PendingCloudDeletion
            {
                CloudId = cloudIdToDelete,
                CloudImagePath = cloudImageToDelete
            });

            // 5. Wake up the background cleaner. If there's internet, it cleans now. If not, the listener will catch it later.
            _ = Task.Run(async () => await ProcessPendingDeletionsAsync());
        }
    }

    public async Task<List<Recipe>> GetFavoriteRecipesAsync()
    {
        await Init();

        // 1. Get all recipes ordered by rating
        var allItems = await Database.Table<Recipe>()
                                     .OrderByDescending(r => r.Rating)
                                     .ToListAsync();

        if (!allItems.Any()) return new List<Recipe>();

        double maxRating = allItems.First().Rating;

        // 2. Logic: If more than 30 have the MAX rating, return all of them.
        // Otherwise, return the top 30.
        var topRatedCount = allItems.Count(r => r.Rating == maxRating && maxRating > 0);

        if (topRatedCount >= 30)
        {
            return allItems.Where(r => r.Rating == maxRating).ToList();
        }

        return allItems.Take(30).Where(r => r.Rating > 0).ToList();
    }
    #endregion
    //--------------


    //--------------
    #region Ingredients CRUD
    //--------------
    public async Task<List<Ingredient>> GetIngredientsAsync(int recipeId)
    {
        await Init();
        return await Database.Table<Ingredient>().Where(i => i.RecipeId == recipeId).ToListAsync();
    }

    public async Task<int> SaveIngredientAsync(Ingredient item)
    {
        await Init();
        if (item.Id != 0)
            return await Database.UpdateAsync(item);
        else
            return await Database.InsertAsync(item);
    }

    public async Task<int> DeleteIngredientAsync(Ingredient item)
    {
        await Init();
        return await Database.DeleteAsync(item);
    }

    public async Task<List<Ingredient>> GetIngredientsByNameAsync(string name)
    {
        await Init();
        return await Database.Table<Ingredient>().Where(i => i.Name == name).ToListAsync();
    }
    #endregion
    //--------------


    //--------------
    #region Steps CRUD
    //--------------
    public async Task<List<RecipeStep>> GetStepsAsync(int recipeId)
    {
        await Init();
        return await Database.Table<RecipeStep>().Where(s => s.RecipeId == recipeId).ToListAsync();
    }

    public async Task<int> SaveStepAsync(RecipeStep item)
    {
        await Init();
        if (item.Id != 0)
            return await Database.UpdateAsync(item);
        else
            return await Database.InsertAsync(item);
    }

    public async Task<int> DeleteStepAsync(RecipeStep item)
    {
        await Init();
        return await Database.DeleteAsync(item);
    }
    #endregion
    //--------------


    //--------------
    #region Folders CRUD
    //--------------
    public async Task<List<RecipeFolder>> GetFoldersAsync()
    {
        await Init();
        return await Database.Table<RecipeFolder>().ToListAsync();
    }

    public async Task<int> SaveFolderAsync(RecipeFolder item)
    {
        await Init();
        if (item.Id != 0)
            return await Database.UpdateAsync(item);
        else
            return await Database.InsertAsync(item);
    }

    public async Task<int> DeleteFolderAsync(RecipeFolder item)
    {
        await Init();
        return await Database.DeleteAsync(item);
    }
    #endregion
    //--------------


    //--------------
    #region Recipe to Folder Mapping (Many-to-Many)
    //--------------
    public async Task AddRecipeToFolderAsync(int recipeId, int folderId)
    {
        await Init();

        // Check for existing relationship to prevent duplicates
        var existing = await Database.Table<RecipeFolderMapping>()
            .Where(m => m.RecipeId == recipeId && m.FolderId == folderId)
            .FirstOrDefaultAsync();

        if (existing == null)
        {
            await Database.InsertAsync(new RecipeFolderMapping
            {
                RecipeId = recipeId,
                FolderId = folderId
            });
        }
    }

    public async Task<List<Recipe>> GetRecipesInFolderAsync(int folderId)
    {
        await Init();

        var mappings = await Database.Table<RecipeFolderMapping>()
                                     .Where(m => m.FolderId == folderId)
                                     .ToListAsync();

        var recipeIds = mappings.Select(m => m.RecipeId).ToList();

        if (!recipeIds.Any()) return new List<Recipe>();

        // Retrieve actual recipe objects based on the mapped IDs
        var allRecipes = await GetRecipesAsync();
        return allRecipes.Where(r => recipeIds.Contains(r.Id)).ToList();
    }

    /// <summary>
    /// Retrieves recipes that are not assigned to any folder (for the root library view).
    /// </summary>
    public async Task<List<Recipe>> GetRecipesWithoutFolderAsync()
    {
        await Init();

        var allMappings = await Database.Table<RecipeFolderMapping>().ToListAsync();
        var mappedRecipeIds = allMappings.Select(m => m.RecipeId).Distinct().ToList();

        var allRecipes = await GetRecipesAsync();
        return allRecipes.Where(r => !mappedRecipeIds.Contains(r.Id)).ToList();
    }

    public async Task RemoveAllRecipesFromFolderAsync(int folderId)
    {
        await Init();
        var mappings = await Database.Table<RecipeFolderMapping>()
                                     .Where(m => m.FolderId == folderId)
                                     .ToListAsync();

        foreach (var map in mappings)
        {
            await Database.DeleteAsync(map);
        }
    }

    public async Task<List<RecipeFolder>> GetFoldersForRecipeAsync(int recipeId)
    {
        await Init();
        var mappings = await Database.Table<RecipeFolderMapping>()
                                     .Where(m => m.RecipeId == recipeId)
                                     .ToListAsync();

        var folderIds = mappings.Select(m => m.FolderId).ToList();
        if (!folderIds.Any()) return new List<RecipeFolder>();

        var allFolders = await GetFoldersAsync();
        return allFolders.Where(f => folderIds.Contains(f.Id)).ToList();
    }

    /// <summary>
    /// Syncs a recipe's folder assignments by completely replacing its previous mappings.
    /// </summary>
    public async Task UpdateRecipeFoldersAsync(int recipeId, List<int> newFolderIds)
    {
        await Init();

        // 1. Clear existing mappings for this recipe
        var existingMappings = await Database.Table<RecipeFolderMapping>()
                                             .Where(m => m.RecipeId == recipeId)
                                             .ToListAsync();
        foreach (var map in existingMappings)
        {
            await Database.DeleteAsync(map);
        }

        // 2. Insert the updated selections
        foreach (var folderId in newFolderIds)
        {
            await Database.InsertAsync(new RecipeFolderMapping
            {
                RecipeId = recipeId,
                FolderId = folderId
            });
        }
    }
    #endregion
    //--------------


    //--------------
    #region Cloud Sharing & Importing (Folders)
    //--------------

    /// <summary>
    /// Builds a full cloud-ready tree model of a folder, its recipes, and all subfolders.
    /// Automatically uploads any local-only recipes to the cloud during the process.
    /// </summary>
    public async Task<SharedFolderCloudModel> BuildSharedFolderTreeAsync(RecipeFolder rootFolder)
    {
        await Init();

        // Fetch all folders once to avoid querying the DB in every recursive step
        var allFolders = await GetFoldersAsync();

        var rootNode = await BuildFolderNodeRecursiveAsync(rootFolder, allFolders);

        // Serialize the entire complex tree into a single, safe JSON string
        string jsonPayload = System.Text.Json.JsonSerializer.Serialize(rootNode);

        return new SharedFolderCloudModel
        {
            BookName = rootFolder.Name,
            RootFolderJson = jsonPayload
        };
    }

    /// <summary>
    /// Recursive helper to build nodes for the folder tree.
    /// </summary>
    private async Task<SharedFolderNode> BuildFolderNodeRecursiveAsync(RecipeFolder currentFolder, List<RecipeFolder> allFolders)
    {
        var node = new SharedFolderNode { FolderName = currentFolder.Name };

        // 1. Process Recipes in this folder
        var recipesInFolder = await GetRecipesInFolderAsync(currentFolder.Id);
        foreach (var recipe in recipesInFolder)
        {
            // If the recipe hasn't been uploaded yet, upload it now to get a CloudId
            if (string.IsNullOrEmpty(recipe.CloudId))
            {
                // Ensure full recipe data is loaded before upload (ingredients & steps)
                var ingredients = await GetIngredientsAsync(recipe.Id);
                var steps = await GetStepsAsync(recipe.Id);
                recipe.Ingredients = new System.Collections.ObjectModel.ObservableCollection<Ingredient>(ingredients);
                recipe.Steps = new System.Collections.ObjectModel.ObservableCollection<RecipeStep>(steps);

                await _firestoreService.SaveRecipeToCloudAsync(recipe);
                await SaveRecipeAsync(recipe); // Save the new CloudId to local SQLite
            }

            if (!string.IsNullOrEmpty(recipe.CloudId))
            {
                node.RecipeIds.Add(recipe.CloudId);
            }
        }

        // 2. Process Subfolders recursively
        var subFolders = allFolders.Where(f => f.ParentFolderId == currentFolder.Id).ToList();
        foreach (var subFolder in subFolders)
        {
            var childNode = await BuildFolderNodeRecursiveAsync(subFolder, allFolders);
            node.SubFolders.Add(childNode);
        }

        return node;
    }

    /// <summary>
    /// Unpacks a shared folder JSON string, downloads missing recipes, and builds the local folder tree.
    /// </summary>
    public async Task ImportSharedFolderAsync(string jsonPayload, int? targetParentFolderId)
    {
        await Init();

        if (string.IsNullOrWhiteSpace(jsonPayload)) return;

        try
        {
            // 1. Deserialize the flat JSON string back into our C# tree structure
            var rootNode = JsonSerializer.Deserialize<SharedFolderNode>(jsonPayload);

            if (rootNode != null)
            {
                // 2. Start the recursive unpacking process
                await ProcessFolderNodeAsync(rootNode, targetParentFolderId);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error unpacking shared folder: {ex.Message}");
        }
    }

    /// <summary>
    /// Recursively processes a node, creates local folders, downloads missing recipes, and maps them.
    /// </summary>
    private async Task ProcessFolderNodeAsync(SharedFolderNode node, int? parentFolderId)
    {
        // Step A: Create the local folder in SQLite
        var newFolder = new RecipeFolder
        {
            Name = node.FolderName,
            ParentFolderId = parentFolderId
        };

        await SaveFolderAsync(newFolder);
        int currentLocalFolderId = newFolder.Id;

        // Step B: Process the recipes in this folder
        if (node.RecipeIds != null && node.RecipeIds.Any())
        {
            foreach (var cloudId in node.RecipeIds)
            {
                // Check if we already have this recipe locally (saves bandwidth!)
                var existingRecipe = await Database.Table<Recipe>().Where(r => r.CloudId == cloudId).FirstOrDefaultAsync();

                int localRecipeId = 0;

                if (existingRecipe != null)
                {
                    localRecipeId = existingRecipe.Id;
                }
                else
                {
                    // Recipe is missing locally. Fetch it from Firestore!
                    var downloadedRecipe = await _firestoreService.GetRecipeFromCloudAsync(cloudId);

                    if (downloadedRecipe != null)
                    {

                        downloadedRecipe.Id = 0;
                        downloadedRecipe.CloudId = null;
                        downloadedRecipe.Rating = 0; 
                        downloadedRecipe.LastCookedDate = null;

                        // Save the base recipe to SQLite to generate a local ID
                        await SaveRecipeAsync(downloadedRecipe);
                        localRecipeId = downloadedRecipe.Id;

                        // Save its inner ingredients locally
                        if (downloadedRecipe.Ingredients != null)
                        {
                            foreach (var ing in downloadedRecipe.Ingredients)
                            {
                                ing.RecipeId = localRecipeId;
                                await SaveIngredientAsync(ing);
                            }
                        }

                        // Save its inner steps locally
                        if (downloadedRecipe.Steps != null)
                        {
                            foreach (var step in downloadedRecipe.Steps)
                            {
                                step.RecipeId = localRecipeId;
                                await SaveStepAsync(step);
                            }
                        }
                    }
                }

                // Map the recipe (either existing or newly downloaded) to our new local folder
                if (localRecipeId != 0)
                {
                    await AddRecipeToFolderAsync(localRecipeId, currentLocalFolderId);
                }
            }
        }

        // Step C: Dive down! Process subfolders recursively
        if (node.SubFolders != null && node.SubFolders.Any())
        {
            foreach (var subNode in node.SubFolders)
            {
                // Notice how we pass 'currentLocalFolderId' as the new parent ID
                await ProcessFolderNodeAsync(subNode, currentLocalFolderId);
            }
        }
    }

    /// <summary>
    /// Processes the local queue of pending shared list deletions. 
    /// Decrements the user reference count on the cloud document, updating or completely purging it if no partners remain.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task ProcessExpiredSharedListsAsync()
    {
        try
        {
            // Abort immediately if there is no active internet connection
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;
            await Init();

            // Fetch all items from the pending synchronization queue that are ready for execution
            var expiredItems = await Database.Table<PendingSharedListDeletion>()
                                             .Where(x => x.ExpiresAt <= DateTime.UtcNow)
                                             .ToListAsync();

            if (!expiredItems.Any()) return;

            var authService = IPlatformApplication.Current.Services.GetService<IFirebaseAuthService>();
            string currentUid = authService?.GetCurrentUserId();

            foreach (var item in expiredItems)
            {
                bool handled = false;
                var cloudList = await _firestoreService.GetSharedListFromCloudAsync(item.SharedListId);

                if (cloudList == null)
                {
                    // The document is already gone from the cloud, mark as handled
                    handled = true;
                }
                else
                {
                    // Remove the current user from the remote partners collection
                    if (!string.IsNullOrEmpty(currentUid) && cloudList.PartnerUids.Contains(currentUid))
                    {
                        cloudList.PartnerUids.Remove(currentUid);
                    }

                    // Complete cloud purge condition: No active partners left OR the absolute TTL has expired
                    if (cloudList.PartnerUids.Count == 0 || DateTime.UtcNow > cloudList.ExpiresAt)
                    {
                        handled = await _firestoreService.DeleteSharedListFromCloudAsync(item.SharedListId);
                    }
                    else
                    {
                        // Other partners are still active, simply update the reference array in the cloud
                        await _firestoreService.UpdateSharedListMetadataAsync(cloudList);
                        handled = true;
                    }
                }

                // If the cloud synchronization transaction succeeded, remove from the local queue
                if (handled)
                {
                    await Database.DeleteAsync(item);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error processing expired lists: {ex.Message}");
        }
    }

    /// <summary>
    /// Adds a shared shopping list to the TTL queue.
    /// </summary>
    public async Task RegisterSharedListForDeletionAsync(string cloudId, DateTime expirationDate)
    {
        await Init();
        await Database.InsertAsync(new PendingSharedListDeletion
        {
            SharedListId = cloudId,
            ExpiresAt = expirationDate
        });
    }

    #endregion
    //--------------


    //--------------
    #region Meal Planner (Scheduled Meals & Categories)
    //--------------

    public async Task<List<ScheduledMeal>> GetScheduledMealsAsync(DateTime startDate, DateTime endDate)
    {
        await Init();
        return await Database.Table<ScheduledMeal>()
                                .Where(m => m.Date >= startDate && m.Date <= endDate)
                                .ToListAsync();
    }

    public async Task<int> SaveScheduledMealAsync(ScheduledMeal meal)
    {
        await Init();
        if (meal.Id != 0)
            return await Database.UpdateAsync(meal);
        else
            return await Database.InsertAsync(meal);
    }

    public async Task<int> DeleteScheduledMealAsync(ScheduledMeal meal)
    {
        await Init();
        return await Database.DeleteAsync(meal);
    }

    public async Task<List<DailyMealCategory>> GetMealCategoriesAsync(DateTime date)
    {
        await Init();
        return await Database.Table<DailyMealCategory>()
                             .Where(c => c.Date == date)
                             .OrderBy(c => c.DisplayOrder)
                             .ToListAsync();
    }

    public async Task SaveMealCategoriesAsync(DateTime date, List<DailyMealCategory> categories)
    {
        await Init();

        // Clear existing categories for the specific date to prevent duplicates
        var existing = await Database.Table<DailyMealCategory>().Where(c => c.Date == date).ToListAsync();
        foreach (var item in existing)
        {
            await Database.DeleteAsync(item);
        }

        // Insert new categories containing updated drag-and-drop order
        await Database.InsertAllAsync(categories);
    }
    #endregion
    //--------------


    //--------------
    #region Ingredient Conversion Seeding
    //--------------

    public async Task UpdateIngredientConversionAsync(IngredientConversion conversion)
    {
        await Init();
        await Database.UpdateAsync(conversion);
    }

    /// <summary>
    /// Merges the shipped dictionary of products (category, what a cup weighs) into the database: products that are missing are added,
    /// and a known product that has no cup weight yet gets the shipped one. What the user added or changed is never overwritten.
    /// </summary>
    public async Task SeedIngredientsFromJsonAsync()
    {
        try
        {
            using var stream = await FileSystem.OpenAppPackageFileAsync("ingredients.json");
            using var reader = new StreamReader(stream);
            var seed = JsonSerializer.Deserialize<List<IngredientConversion>>(await reader.ReadToEndAsync()) ?? new();

            var known = (await Database.Table<IngredientConversion>().ToListAsync()).GroupBy(c => Hebrew.Key(c.Keyword)).ToDictionary(g => g.Key, g => g.First());
            var missing = new List<IngredientConversion>();
            foreach (var item in seed)
            {
                if (!known.TryGetValue(Hebrew.Key(item.Keyword), out var have)) missing.Add(item);
                else if (AppConstants.Moves.Contains((have.Category, item.Category)))
                {
                    foreach (var table in new[] { nameof(SavedShoppingListItem), nameof(AbstractShoppingListItem) })
                        await Database.ExecuteAsync($"UPDATE {table} SET Category = ? WHERE Name = ? AND Category = ?", item.Category, have.Keyword, have.Category);
                    have.Category = item.Category;
                    await Database.UpdateAsync(have);
                }
                else if (have.AmountPerCup == 0 && item.AmountPerCup > 0)
                {
                    have.AmountPerCup = item.AmountPerCup;
                    have.BaseUnit = item.BaseUnit;
                    await Database.UpdateAsync(have);
                }
            }
            await Database.InsertAllAsync(missing);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error seeding ingredients: {ex.Message}");
        }
    }

    /// <summary>Moves everything saved under an old category name to its new one (see <see cref="AppConstants.LegacyCategories"/>). Harmless once nothing uses the old names.</summary>
    private async Task MigrateCategoriesAsync()
    {
        foreach (var (oldName, newName) in AppConstants.LegacyCategories)
            foreach (var table in new[] { nameof(IngredientConversion), nameof(SavedShoppingListItem), nameof(AbstractShoppingListItem) })
                await Database.ExecuteAsync($"UPDATE {table} SET Category = ? WHERE Category = ?", newName, oldName);
    }

    /// <summary>Installs seeded before the fix stored ml as מ"ל (plain quote), which never matched the app's מ״ל.</summary>
    private Task<int> FixUnitSpellingAsync() =>
        Database.ExecuteAsync("UPDATE IngredientConversion SET BaseUnit = ? WHERE BaseUnit = ?", "מ״ל", "מ\"ל");

    /// <summary>Loads the trained lexicon that ships with the app plus everything this user taught it, and saves whatever it learns from now on.</summary>
    private async Task LoadLexiconAsync()
    {
        Lexicon lexicon;
        try
        {
            using var stream = await FileSystem.OpenAppPackageFileAsync("lexicon.json");
            lexicon = Lexicon.Load(stream);
        }
        catch { lexicon = Lexicon.Default(); } // a missing or broken seed file must not stop the app: it starts with the built-in units and learns from there
        foreach (var learned in await Database.Table<LearnedForm>().ToListAsync()) lexicon.Add(learned.ToForm());
        lexicon.Learned += form => _ = Database.InsertOrReplaceAsync(LearnedForm.From(form));
        Lexicon.Current = lexicon;
    }

    public async Task<List<IngredientConversion>> GetIngredientConversionsAsync()
    {
        return await Database.Table<IngredientConversion>().ToListAsync();
    }

    public async Task AddIngredientConversionAsync(IngredientConversion conversion)
    {
        await Init();
        await Database.InsertAsync(conversion);
    }
    #endregion
    //--------------


    //--------------
    #region Saved Shopping Lists CRUD
    //--------------

    /// <summary>
    /// Retrieves all saved shopping lists, ordered by creation date (newest first).
    /// </summary>
    public async Task<List<SavedShoppingList>> GetSavedShoppingListsAsync()
    {
        await Init();
        return await Database.Table<SavedShoppingList>().OrderByDescending(l => l.CreatedAt).ToListAsync();
    }

    /// <summary>
    /// Retrieves a specific shopping list by its ID.
    /// </summary>
    public async Task<SavedShoppingList> GetSavedShoppingListAsync(int listId)
    {
        await Init();
        return await Database.Table<SavedShoppingList>().Where(l => l.Id == listId).FirstOrDefaultAsync();
    }

    /// <summary>
    /// Inserts a new shopping list or updates an existing one.
    /// </summary>
    public async Task<int> SaveShoppingListAsync(SavedShoppingList list)
    {
        await Init();
        if (list.Id != 0)
        {
            return await Database.UpdateAsync(list);
        }
        else
        {
            list.CreatedAt = DateTime.Now;
            return await Database.InsertAsync(list);
        }
    }

    /// <summary>
    /// Deletes a shopping list and all its associated items.
    /// </summary>
    public async Task DeleteShoppingListAsync(SavedShoppingList list)
    {
        await Init();

        var items = await GetItemsForShoppingListAsync(list.Id);
        foreach (var item in items)
        {
            await Database.DeleteAsync(item);
        }

        if (list.IsShared && !string.IsNullOrEmpty(list.CloudId))
        {
            await Database.InsertAsync(new PendingSharedListDeletion
            {
                SharedListId = list.CloudId,
                ExpiresAt = DateTime.UtcNow 
            });
            _ = Task.Run(async () => await ProcessExpiredSharedListsAsync());
        }

        await Database.DeleteAsync(list);
    }

    /// <summary>
    /// Retrieves all items belonging to a specific shopping list.
    /// </summary>
    public async Task<List<SavedShoppingListItem>> GetItemsForShoppingListAsync(int listId)
    {
        await Init();
        return await Database.Table<SavedShoppingListItem>().Where(i => i.ListId == listId).ToListAsync();
    }

    public async Task<int> SaveShoppingListItemAsync(SavedShoppingListItem item)
    {
        await Init();
        if (item.Id != 0)
            return await Database.UpdateAsync(item);
        else
            return await Database.InsertAsync(item);
    }

    public async Task<int> DeleteShoppingListItemAsync(SavedShoppingListItem item)
    {
        await Init();
        return await Database.DeleteAsync(item);
    }

    /// <summary>
    /// Overwrites the items of a specific shopping list with a new static snapshot.
    /// </summary>
    public async Task SaveStaticShoppingListItemsAsync(int listId, List<SavedShoppingListItem> items)
    {
        await Init();

        // 1. Delete all old items for this specific list to prevent duplication loops
        var oldItems = await Database.Table<SavedShoppingListItem>().Where(i => i.ListId == listId).ToListAsync();
        foreach (var oldItem in oldItems)
        {
            await Database.DeleteAsync(oldItem);
        }

        // 2. Insert the fresh snapshot from the cloud (or from local generation)
        foreach (var item in items)
        {
            await Database.InsertAsync(item);
        }

    }

    public async Task<UserDictionary> GetUserDictionaryAsync(string itemName, string unit)
    {
        await Init();
        return await Database.Table<UserDictionary>()
                             .FirstOrDefaultAsync(u => u.ItemBaseName == itemName && u.UnitBaseName == unit);
    }

    public async Task SaveUserDictionaryAsync(UserDictionary dict)
    {
        await Init();
        if (dict.Id != 0)
            await Database.UpdateAsync(dict);
        else
            await Database.InsertAsync(dict);
    }
    #endregion
    //--------------

    //--------------
    #region Abstract Shopping Lists CRUD
    //--------------

    public async Task<List<AbstractShoppingList>> GetAbstractShoppingListsAsync()
    {
        await Init();
        return await Database.Table<AbstractShoppingList>().OrderByDescending(l => l.CreatedAt).ToListAsync();
    }

    public async Task<AbstractShoppingList> GetAbstractShoppingListAsync(int listId)
    {
        await Init();
        return await Database.Table<AbstractShoppingList>().Where(l => l.Id == listId).FirstOrDefaultAsync();
    }

    public async Task<int> SaveAbstractShoppingListAsync(AbstractShoppingList list)
    {
        await Init();
        if (list.Id != 0)
        {
            return await Database.UpdateAsync(list);
        }
        else
        {
            list.CreatedAt = DateTime.Now;
            return await Database.InsertAsync(list);
        }
    }

    public async Task DeleteAbstractShoppingListAsync(AbstractShoppingList list)
    {
        await Init();
        var items = await GetItemsForAbstractListAsync(list.Id);
        foreach (var item in items)
        {
            await Database.DeleteAsync(item);
        }
        await Database.DeleteAsync(list);
    }

    public async Task<List<AbstractShoppingListItem>> GetItemsForAbstractListAsync(int listId)
    {
        await Init();
        return await Database.Table<AbstractShoppingListItem>().Where(i => i.ListId == listId).ToListAsync();
    }

    public async Task<int> SaveAbstractShoppingListItemAsync(AbstractShoppingListItem item)
    {
        await Init();
        item.UpdateDisplayText();
        if (item.Id != 0)
            return await Database.UpdateAsync(item);
        else
            return await Database.InsertAsync(item);
    }

    public async Task<int> DeleteAbstractShoppingListItemAsync(AbstractShoppingListItem item)
    {
        await Init();
        return await Database.DeleteAsync(item);
    }

    #endregion
    //--------------
}