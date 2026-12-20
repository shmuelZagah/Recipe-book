using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Recipe_book.Helpers;
using Recipe_book.Ingredients;
using Recipe_book.Models.Cloud;
using Recipe_book.Models.Shopping;
using Recipe_book.ViewModels;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Recipe_book.Services.Shopping;

public class ShoppingListActionService
{
    private readonly RecipesDatabase _database;

    public ShoppingListActionService(RecipesDatabase database)
    {
        _database = database;
    }

    /// <summary>Saves a new list made of several existing lists. The same product (plural or singular, g or kg) becomes one line.</summary>
    public async Task MergeListsAsync(int newListId, List<SavedShoppingList> sourceLists)
    {
        var merged = new List<SavedShoppingListItem>();
        foreach (var list in sourceLists)
            foreach (var item in await _database.GetItemsForShoppingListAsync(list.Id))
                merged.Add(new SavedShoppingListItem
                {
                    ListId = newListId, Name = item.Name, Quantity = item.Quantity, Unit = item.Unit, Note = item.Note,
                    Category = string.IsNullOrWhiteSpace(item.Category) ? "כללי" : item.Category,
                });

        ShoppingMerger.Merge(merged, Lexicon.Current);
        foreach (var item in merged) item.UpdateDisplayText();
        await _database.SaveStaticShoppingListItemsAsync(newListId, merged);
    }

    /// <summary>Adds a typed line to a list, merging it into the same product when it is already there.</summary>
    public async Task<SavedShoppingListItem> AddAsync(int listId, Parsed line, string category)
    {
        var items = await _database.GetItemsForShoppingListAsync(listId);
        var item = ShoppingMerger.Add(items, line, Lexicon.Current, () => new SavedShoppingListItem { ListId = listId, Category = category });
        await _database.SaveShoppingListItemAsync(item);
        return item;
    }

    public async Task AddToTemplateAsync(int templateId, Parsed line, string category)
    {
        var items = await _database.GetItemsForAbstractListAsync(templateId);
        var item = ShoppingMerger.Add(items, line, Lexicon.Current, () => new AbstractShoppingListItem { ListId = templateId, Category = category });
        await _database.SaveAbstractShoppingListItemAsync(item);
    }

    /// <summary>
    /// The user fixed how an item is written: remember it, fix it in every list and template, and merge the lines that became equal.
    /// Shared lists are skipped: the cloud keys their items by name.
    /// </summary>
    public async Task CorrectEverywhereAsync(string oldPhrase, string newText)
    {
        var target = Corrections.Teach(oldPhrase, newText, Lexicon.Current);

        foreach (var list in (await _database.GetSavedShoppingListsAsync()).Where(l => !l.IsShared))
            await FixAsync(await _database.GetItemsForShoppingListAsync(list.Id), oldPhrase, target,
                           _database.SaveShoppingListItemAsync, _database.DeleteShoppingListItemAsync);

        foreach (var template in await _database.GetAbstractShoppingListsAsync())
            await FixAsync(await _database.GetItemsForAbstractListAsync(template.Id), oldPhrase, target,
                           _database.SaveAbstractShoppingListItemAsync, _database.DeleteAbstractShoppingListItemAsync);
    }

    private static async Task FixAsync<T>(List<T> items, string oldPhrase, Parsed target, Func<T, Task<int>> save, Func<T, Task<int>> delete) where T : IShoppingLine
    {
        var (fixedCount, absorbed) = Corrections.Apply(items, oldPhrase, target, Lexicon.Current);
        if (fixedCount == 0 && absorbed.Count == 0) return;

        foreach (var item in absorbed) await delete(item);
        foreach (var item in items) await save(item);
    }

    /// <summary>
    /// Formats the layout parameters and dispatches a plain text or cloud link sheet share request.
    /// </summary>
    public async Task ExecuteSharePipelineAsync(SavedShoppingList currentList, ObservableCollection<ShoppingItemGroup> groupedItems, string shareOption)
    {
        string textToShare = "";

        if (shareOption == "טקסט רגיל")
        {
            var sb = new StringBuilder();
            sb.AppendLine($"*{currentList?.Title ?? "רשימת קניות"}:*");
            sb.AppendLine();

            foreach (var group in groupedItems)
            {
                sb.AppendLine($"--- *{group.CategoryName}* ---");
                foreach (var item in group)
                {
                    sb.AppendLine($"{(item.IsBought ? "✅" : "🔲")} {item.DisplayText}{(item.HasNote ? $" ({item.Note})" : "")}");
                }
                sb.AppendLine();
            }
            textToShare = sb.ToString();
        }
        else if (shareOption == "קישור לאפליקציה")
        {
            var authService = IPlatformApplication.Current.Services.GetService<IFirebaseAuthService>();
            string currentUid = authService?.GetCurrentUserId() ?? "Unknown";

            // 1. Prepare the Parent Document (Metadata)
            var cloudModel = new SharedShoppingListCloudModel
            {
                ListName = currentList?.Title ?? "רשימה משותפת",
                UpdatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.SpecifyKind(DateTime.UtcNow.AddMonths(6), DateTimeKind.Utc)
            };
            cloudModel.PartnerUids.Add(currentUid);

            var allItemNames = new HashSet<string>();
            var itemsListDto = new List<SharedCloudItemDto>();

            // 2. Prepare the Items Sub-Collection
            foreach (var group in groupedItems)
            {
                foreach (var item in group)
                {
                    allItemNames.Add(item.Name);
                    itemsListDto.Add(new SharedCloudItemDto
                    {
                        DocumentId = item.Name.Replace("/", "_"), // Use item name as Document ID
                        N = item.Name,
                        Q = item.Quantity,
                        U = string.IsNullOrWhiteSpace(item.Unit) ? "יחידות" : item.Unit,
                        C = item.Category,
                        IsBought = item.IsBought,
                        LastActionBy = currentUid
                    });
                }
            }

            var allConversions = await _database.GetIngredientConversionsAsync();
            var relevantConversions = allConversions.Where(c => allItemNames.Contains(c.Keyword)).ToList();
            var convsListDto = new List<SharedCloudConversionDto>();

            // 3. Prepare the Conversions Sub-Collection
            foreach (var conv in relevantConversions)
            {
                convsListDto.Add(new SharedCloudConversionDto
                {
                    DocumentId = conv.Keyword.Replace("/", "_"),
                    K = conv.Keyword,
                    B = conv.BaseUnit,
                    A = conv.AmountPerCup,
                    C = conv.Category
                });
            }

            var firestoreService = new FirestoreService();
            // Upload using the new Sub-Collections method
            string newCloudId = await firestoreService.UploadSharedListWithSubCollectionsAsync(cloudModel, itemsListDto, convsListDto);

            if (string.IsNullOrEmpty(newCloudId))
            {
                await Application.Current.MainPage.DisplayAlert("שגיאה", "לא הצלחנו לייצר קישור לענן. אנא בדוק את החיבור לאינטרנט.", "אישור");
                return;
            }

            currentList.CloudId = newCloudId;
            currentList.IsShared = true;
            await _database.SaveShoppingListAsync(currentList);

            string deepLink = $"https://recipe-book-d9389.web.app/sharelist?id={newCloudId}";

            var sbLink = new StringBuilder();
            sbLink.AppendLine($"*{cloudModel.ListName}*");
            sbLink.AppendLine("שלחתי לך רשימת קניות מרוכזת באפליקציה!");
            sbLink.AppendLine("לחץ על הקישור כדי שניכנס ונהל אותה יחד:");
            sbLink.AppendLine();
            sbLink.AppendLine(deepLink);

            textToShare = sbLink.ToString();
        }

        await Share.Default.RequestAsync(new ShareTextRequest { Text = textToShare, Title = "שיתוף רשימת קניות" });
    }
}

