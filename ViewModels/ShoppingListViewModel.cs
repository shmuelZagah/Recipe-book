using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plugin.Firebase.Firestore;
using Recipe_book.Helpers;
using Recipe_book.Ingredients;
using Recipe_book.Models.Cloud;
using Recipe_book.Models.Enums;
using Recipe_book.Models.Shopping;
using Recipe_book.Services;
using Recipe_book.Services.Shopping;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Recipe_book.ViewModels;

public partial class ShoppingListViewModel : ObservableObject
{
    private readonly RecipesDatabase _database;
    private readonly ShoppingListBuilderService _builderService;
    private readonly ShoppingListActionService _actionService;
    private string _pendingNewListName;

    //------------------------------
    #region UI Properties
    //------------------------------

    public static int? PendingImportId { get; set; }
    public static Action RefreshActivePage;

    [ObservableProperty] private string emptyViewText = "אין מצרכים ברשימה זו";
    [ObservableProperty] private SavedShoppingList currentShoppingList;
    public ObservableCollection<SavedShoppingList> SavedLists { get; } = new();
    public ObservableCollection<ShoppingItemGroup> GroupedShoppingItems { get; } = new();
    public ObservableCollection<SelectableListDto> MergeableLists { get; } = new();

    [ObservableProperty] private bool isListsMenuOpen = false;
    [ObservableProperty] private bool isLoading = false;
    [ObservableProperty] private string loadingText = String.Empty;
    [ObservableProperty] private bool isMergeModeActive = false;
    [ObservableProperty] private bool hasValidList = true;
    [ObservableProperty] private string statusText;

    // Wizard Panel State Properties
    [ObservableProperty][NotifyPropertyChangedFor(nameof(IsHeaderClosed))] private bool isHeaderOpen = false;
    public bool IsHeaderClosed => !IsHeaderOpen;

    [ObservableProperty] private DateRangeType selectedRangeType = DateRangeType.Week;
    [ObservableProperty] private bool isCustomRollingVisible;
    [ObservableProperty] private bool isSpecificDatesVisible;
    [ObservableProperty] private int customOffsetDays = 0;
    [ObservableProperty] private int customDurationDays = 7;
    [ObservableProperty] private DateTime specificStartDate = DateTime.Today;
    [ObservableProperty] private DateTime specificEndDate = DateTime.Today.AddDays(7);
    [ObservableProperty] private bool isEmptyListTemp = false;

    public ObservableCollection<AbstractShoppingList> AbstractLists { get; } = new();
    private int? _selectedAbstractListIdForCreation;
    [ObservableProperty] private bool isEditingTemplateMode = false;
    [ObservableProperty] private AbstractShoppingList currentAbstractTemplate;

    private IDisposable _cloudListener;
    private bool _isSyncingFromCloud = false;

    [ObservableProperty] private string freeTextInput;


    [ObservableProperty] private bool isEditDisplayModalOpen;
    [ObservableProperty] private string editModalText;
    [ObservableProperty] private string editModalNote;
    [ObservableProperty] private double editModalQuantity;
    private SavedShoppingListItem _itemBeingEdited;

    #endregion
    //------------------------------

    public ShoppingListViewModel(RecipesDatabase database, ShoppingListBuilderService builderService, ShoppingListActionService actionService)
    {
        _database = database;
        _builderService = builderService;
        _actionService = actionService;

        RefreshActivePage = () => { MainThread.BeginInvokeOnMainThread(async () => await InitializeAutoLoadAsync()); };
    }

    #region Auto Load & Base List Switch
    public async Task InitializeAutoLoadAsync()
    {
        await LoadAllListsAsync();
        if (SavedLists.Count == 0)
        {
            CurrentShoppingList = new SavedShoppingList { Title = "אין רשימות כרגע", Id = -1 };
            HasValidList = false; EmptyViewText = ""; GroupedShoppingItems.Clear();
            StatusText = "לא קיימות רשימות. לחץ על ה- + ליצירת רשימה חדשה.";
            return;
        }

        HasValidList = true; EmptyViewText = "אין מצרכים ברשימה זו";

        if (PendingImportId.HasValue)
        {
            var targetList = SavedLists.FirstOrDefault(l => l.Id == PendingImportId.Value);
            PendingImportId = null;
            if (targetList != null) { await SwitchListAsync(targetList); return; }
        }

        if (CurrentShoppingList == null || CurrentShoppingList.Id == -1) CurrentShoppingList = SavedLists.First();
        await SwitchListAsync(CurrentShoppingList);
    }

    public async Task LoadAllListsAsync()
    {
        var lists = await _database.GetSavedShoppingListsAsync();
        SavedLists.Clear();
        foreach (var list in lists) SavedLists.Add(list);

        var abstractLists = await _database.GetAbstractShoppingListsAsync();
        AbstractLists.Clear();
        foreach (var aList in abstractLists) AbstractLists.Add(aList);
    }

    [RelayCommand] public void ToggleListsMenu() => IsListsMenuOpen = !IsListsMenuOpen;

    //------------------------------
    #region Search, Filter, Sorting, Swipe Actions
    //------------------------------

    private List<SavedShoppingListItem> _master = new(); // every item of the open list or template; the screen shows the part that passes the search and the filter
    private CancellationTokenSource _undoTimer;
    private Func<Task> _undoAction;

    [ObservableProperty] private string searchQuery = "";
    [ObservableProperty][NotifyPropertyChangedFor(nameof(FilterLabel))] private string categoryFilter = "";

    /// <summary>What happens to an item once it is ticked: it moves to a "bought" section at the bottom (Sink), disappears (Hide) or stays where it is (Keep). A setting of the page.</summary>
    public const string Sink = "sink", Hide = "hide", Keep = "keep";
    private const string BoughtSection = "נקנו";
    [ObservableProperty] private string boughtMode = Preferences.Default.Get("shopping_bought_mode", Sink);
    [ObservableProperty] private bool isUndoVisible;
    [ObservableProperty] private string undoText = "";

    public string FilterLabel => CategoryFilter.Length > 0 ? $"סינון: {CategoryFilter}" : "סינון";

    partial void OnSearchQueryChanged(string value) => Rebuild();
    partial void OnCategoryFilterChanged(string value) => Rebuild();
    partial void OnBoughtModeChanged(string value)
    {
        Preferences.Default.Set("shopping_bought_mode", value);
        Rebuild();
    }

    private bool Passes(SavedShoppingListItem item)
    {
        if (BoughtMode == Hide && item.IsBought) return false;
        if (CategoryFilter.Length > 0 && item.Category != CategoryFilter) return false;
        var query = Hebrew.Key(SearchQuery ?? "");
        return query.Length == 0 || Hebrew.Key($"{item.Name} {item.DisplayText} {item.Note}").Contains(query);
    }

    /// <summary>
    /// Brings the screen in line with the master list, the search and the filter, by moving what is already shown instead of clearing it,
    /// so the list does not jump back to the top when an item is ticked. In Sink mode the ticked items leave their categories and wait in one "bought" section at the bottom,
    /// so the top of the list holds only what is still to buy.
    /// </summary>
    private void Rebuild()
    {
        var shown = _master.Where(Passes).ToList();
        var wanted = shown.Where(i => !(BoughtMode == Sink && i.IsBought)).GroupBy(i => i.Category ?? "כללי")
            .Select(g => (Name: g.Key, Items: g.ToList()))
            .OrderBy(g => AppConstants.CategoryRank(g.Name)).ToList();
        var bought = shown.Where(i => BoughtMode == Sink && i.IsBought).ToList();
        if (bought.Count > 0) wanted.Add((BoughtSection, bought));

        for (int i = GroupedShoppingItems.Count - 1; i >= 0; i--)
            if (!wanted.Any(g => g.Name == GroupedShoppingItems[i].CategoryName)) GroupedShoppingItems.RemoveAt(i);

        for (int index = 0; index < wanted.Count; index++)
        {
            var (name, items) = wanted[index];
            int at = GroupedShoppingItems.ToList().FindIndex(g => g.CategoryName == name);
            if (at < 0) { GroupedShoppingItems.Insert(index, new ShoppingItemGroup(name, items)); continue; }
            if (at != index) GroupedShoppingItems.Move(at, index);

            var group = GroupedShoppingItems[index];
            for (int i = group.Count - 1; i >= 0; i--) if (!items.Contains(group[i])) group.RemoveAt(i);
            for (int i = 0; i < items.Count; i++)
            {
                int from = group.IndexOf(items[i]);
                if (from < 0) group.Insert(i, items[i]);
                else if (from != i) group.Move(from, i);
            }
        }
        EmptyViewText = _master.Count > 0 && GroupedShoppingItems.Count == 0 ? "אין מצרכים שמתאימים לחיפוש או לסינון" : "אין מצרכים ברשימה זו";
    }

    [RelayCommand]
    public async Task OpenFilterMenuAsync()
    {
        const string all = "כל הקטגוריות";
        var present = _master.Select(i => i.Category).Where(c => !string.IsNullOrEmpty(c)).Distinct().OrderBy(AppConstants.CategoryRank).ToList();
        if (await Prompts.ChooseAsync("איזו קטגוריה להציג?", "ביטול", present.Prepend(all)) is { } picked) CategoryFilter = picked == all ? "" : picked;
    }

    /// <summary>The settings of this page: what a ticked item does, and clearing all ticks.</summary>
    [RelayCommand]
    public async Task OpenPageSettingsAsync()
    {
        string Mark(string mode, string text) => BoughtMode == mode ? $"✓ {text}" : text;
        string sink = Mark(Sink, "יורד למטה, בנפרד"), hide = Mark(Hide, "נעלם מהרשימה"), keep = Mark(Keep, "נשאר במקומו");
        const string clear = "נקה את כל הסימונים";

        var choice = await Prompts.ChooseAsync("מה קורה למצרך שסימנו?", "סגור", new[] { sink, hide, keep, clear });
        if (choice == sink) BoughtMode = Sink;
        else if (choice == hide) BoughtMode = Hide;
        else if (choice == keep) BoughtMode = Keep;
        else if (choice == clear) await ClearBoughtItemsAsync();
    }

    /// <summary>Moves the item to another category, and (when asked) remembers it for the product from now on.</summary>
    [RelayCommand]
    public async Task ChangeCategoryAsync(object itemObj)
    {
        if (itemObj is not SavedShoppingListItem item) return;
        var options = AppConstants.ShoppingCategories.Where(c => c != item.Category).ToList();
        if (await Prompts.ChooseAsync($"להעביר את '{item.Name}' ל...", "ביטול", options) is not { } category) return;

        item.Category = category;
        await SaveStoredAsync(item);
        if (!IsEditingTemplateMode && CurrentShoppingList is { IsShared: true }) await PushToCloudAsync(item);
        Rebuild();

        if (await Application.Current.MainPage.DisplayAlert("קטגוריה", $"גם בפעם הבאה ש'{item.Name}' יתווסף?", "כן", "רק כאן"))
            await RememberCategoryAsync(item.Name, item.Unit, category);
    }

    private async Task RememberCategoryAsync(string product, string unit, string category)
    {
        var known = (await _database.GetIngredientConversionsAsync()).FirstOrDefault(c => Hebrew.Key(c.Keyword) == Hebrew.Key(product));
        if (known != null)
        {
            known.Category = category;
            await _database.UpdateIngredientConversionAsync(known);
            return;
        }
        await _database.AddIngredientConversionAsync(new Recipe_book.Models.Recipes.IngredientConversion
        {
            Keyword = product, BaseUnit = Units.Family(string.IsNullOrEmpty(unit) ? Units.None : unit), AmountPerCup = 0, Category = category,
        });
    }

    /// <summary>Deletes the item and offers to bring it back for a few seconds.</summary>
    [RelayCommand]
    public async Task DeleteItemAsync(object itemObj)
    {
        if (itemObj is not SavedShoppingListItem item) return;
        if (!IsEditingTemplateMode && CurrentShoppingList is { IsShared: true })
        {
            await Application.Current.MainPage.DisplayAlert("רשימה משותפת", "מחיקת מצרך ברשימה משותפת עדיין לא נתמכת.", "אישור");
            return;
        }

        if (IsEditingTemplateMode)
        {
            var stored = (await _database.GetItemsForAbstractListAsync(CurrentAbstractTemplate.Id)).FirstOrDefault(i => i.Id == item.Id);
            if (stored == null) return;
            await _database.DeleteAbstractShoppingListItemAsync(stored);
            _undoAction = async () => { stored.Id = 0; await _database.SaveAbstractShoppingListItemAsync(stored); };
        }
        else
        {
            await _database.DeleteShoppingListItemAsync(item);
            _undoAction = async () => { item.Id = 0; await _database.SaveShoppingListItemAsync(item); };
        }

        _master.Remove(item);
        Rebuild();
        await ShowUndoAsync($"'{item.Name}' נמחק");
    }

    private async Task ShowUndoAsync(string text)
    {
        _undoTimer?.Cancel();
        _undoTimer = new CancellationTokenSource();
        var token = _undoTimer.Token;
        UndoText = text;
        IsUndoVisible = true;
        try { await Task.Delay(5000, token); } catch (TaskCanceledException) { return; }
        IsUndoVisible = false;
        _undoAction = null;
    }

    [RelayCommand]
    public async Task UndoDeleteAsync()
    {
        _undoTimer?.Cancel();
        IsUndoVisible = false;
        if (_undoAction == null) return;
        var restore = _undoAction;
        _undoAction = null;
        await restore();
        await GenerateListAsync();
    }

    /// <summary>Saves a change of an item to where it lives: the list, or the template it was mapped from.</summary>
    private async Task SaveStoredAsync(SavedShoppingListItem item)
    {
        if (!IsEditingTemplateMode) { await _database.SaveShoppingListItemAsync(item); return; }
        var stored = (await _database.GetItemsForAbstractListAsync(CurrentAbstractTemplate.Id)).FirstOrDefault(i => i.Id == item.Id);
        if (stored == null) return;
        (stored.Category, stored.Note) = (item.Category, item.Note);
        await _database.SaveAbstractShoppingListItemAsync(stored);
    }

    #endregion
    //------------------------------


    
    [RelayCommand]
    public async Task SwitchListAsync(SavedShoppingList selectedList)
    {
        if (selectedList == null) return;
        IsEditingTemplateMode = false;
        CurrentShoppingList = selectedList;
        IsListsMenuOpen = false; HasValidList = true;
        UpdateStatusText();

        _cloudListener?.Dispose();
        _cloudListener = null;

        await GenerateListAsync();

        if (CurrentShoppingList.IsShared && !string.IsNullOrEmpty(CurrentShoppingList.CloudId))
        {
            var firestore = new FirestoreService();
            _cloudListener = firestore.ListenToSharedListItems(CurrentShoppingList.CloudId, OnCloudListItemsUpdated);
        }
    }


    /// <summary>
    /// Implements surgical Smart UI Merging using strict Value Comparison.
    /// Updates only changed properties directly in the UI without full reloads, 
    /// completely eliminating screen flickering and duplication loops under heavy load.
    /// </summary>
    private void OnCloudListItemsUpdated(IEnumerable<SharedCloudItemDto> cloudItems)
    {
        if (cloudItems == null || CurrentShoppingList == null || CurrentShoppingList.Id == -1) return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            _isSyncingFromCloud = true; // Prevents triggering local PropertyChanged events which cause echo uploads

            try
            {
                // 1. Sync the local SQLite database silently
                var flatList = new List<SavedShoppingListItem>();
                var localNotes = (await _database.GetItemsForShoppingListAsync(CurrentShoppingList.Id)) // the cloud does not carry notes, so keep the local ones
                    .Where(i => i.HasNote).GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First().Note);
                foreach (var cloudItem in cloudItems)
                {
                    string n = cloudItem.N ?? "";
                    string u = string.IsNullOrWhiteSpace(cloudItem.U) ? "יחידות" : cloudItem.U;
                    string c = string.IsNullOrWhiteSpace(cloudItem.C) ? "כללי" : cloudItem.C;

                    string displayUnit = u == "יחידות" ? "" : u;
                    string displayTxt = string.IsNullOrWhiteSpace(displayUnit) ? $"{cloudItem.Q} {n}" : $"{cloudItem.Q} {displayUnit} {n}";

                    flatList.Add(new SavedShoppingListItem
                    {
                        ListId = CurrentShoppingList.Id,
                        Name = n,
                        Quantity = cloudItem.Q,
                        Unit = displayUnit,
                        Note = localNotes.GetValueOrDefault(n, ""),
                        Category = c,
                        DisplayText = displayTxt, // התיקון: שומרים את הטקסט כדי שלא יימחק מהמסד!
                        IsBought = cloudItem.IsBought
                    });
                }

                await _database.SaveStaticShoppingListItemsAsync(CurrentShoppingList.Id, flatList);

                // 2. Surgical UI Merge: Compare values and update existing objects
                var allUiItems = _master.ToList(); // every item of the list, also those a search or filter hides

                foreach (var cloudItem in cloudItems)
                {
                    var existingUiItem = allUiItems.FirstOrDefault(i => i.Name == cloudItem.N);

                    string n = cloudItem.N ?? "";
                    string u = string.IsNullOrWhiteSpace(cloudItem.U) ? "יחידות" : cloudItem.U;
                    string c = string.IsNullOrWhiteSpace(cloudItem.C) ? "כללי" : cloudItem.C;
                    string displayUnit = u == "יחידות" ? "" : u;
                    string displayTxt = string.IsNullOrWhiteSpace(displayUnit) ? $"{cloudItem.Q} {n}" : $"{cloudItem.Q} {displayUnit} {n}";

                    if (existingUiItem != null)
                    {
                        bool isChanged = false;

                        if (existingUiItem.Quantity != cloudItem.Q)
                        {
                            existingUiItem.Quantity = cloudItem.Q;
                            isChanged = true;
                        }

                        if (existingUiItem.IsBought != cloudItem.IsBought)
                        {
                            existingUiItem.IsBought = cloudItem.IsBought;
                            isChanged = true;
                        }

                        if (isChanged)
                        {
                            existingUiItem.DisplayText = displayTxt; // מעדכן ישירות את השדה
                            existingUiItem.UpdateDisplayText();
                        }

                        allUiItems.Remove(existingUiItem);
                    }
                    else
                    {
                        // New item added from cloud: Inject surgically without full reload
                        var newItem = new SavedShoppingListItem
                        {
                            ListId = CurrentShoppingList.Id,
                            Name = n,
                            Quantity = cloudItem.Q,
                            Unit = displayUnit,
                            Category = c,
                            DisplayText = displayTxt, // התיקון: דואג שהטקסט יופיע מיד על המסך!
                            IsBought = cloudItem.IsBought
                        };
                        newItem.UpdateDisplayText();

                        // Attach listener just like GenerateListAsync does
                        newItem.PropertyChanged += async (s, e) =>
                        {
                            if (e.PropertyName == nameof(SavedShoppingListItem.IsBought))
                            {
                                await _database.SaveShoppingListItemAsync(newItem);
                                if (!_isSyncingFromCloud && CurrentShoppingList.IsShared)
                                {
                                    var firestore = new FirestoreService();
                                    var dto = new SharedCloudItemDto
                                    {
                                        DocumentId = newItem.Name.Replace("/", "_"),
                                        N = newItem.Name,
                                        Q = newItem.Quantity,
                                        U = newItem.Unit,
                                        C = newItem.Category,
                                        IsBought = newItem.IsBought
                                    };
                                    await firestore.UpdateSharedListItemAsync(CurrentShoppingList.CloudId, dto);
                                }
                            }
                        };

                        _master.Add(newItem);
                    }
                }

                // 3. Process deletions: items left in 'allUiItems' no longer exist in the cloud
                foreach (var deletedItem in allUiItems) _master.Remove(deletedItem);
                Rebuild();
            }
            finally
            {
                _isSyncingFromCloud = false;
            }
        });
    }


    [RelayCommand]
    public async Task SwitchToTemplateEditAsync(AbstractShoppingList template)
    {
        if (template == null) return;
        CurrentAbstractTemplate = template;
        IsEditingTemplateMode = true;
        CurrentShoppingList = new SavedShoppingList { Title = template.Title, Id = -2 };

        IsListsMenuOpen = false;
        HasValidList = true;
        UpdateStatusText();
        await GenerateListAsync();
    }

    private void UpdateStatusText()
    {
        if (IsEditingTemplateMode)
        {
            StatusText = "מצב עריכת שלד בסיסי (השינויים יישמרו בתבנית)";
            return;
        }

        if (CurrentShoppingList == null) { StatusText = ""; return; }
        if (CurrentShoppingList.StartDate.HasValue && CurrentShoppingList.EndDate.HasValue)
            StatusText = $"לתאריכים: {CurrentShoppingList.StartDate.Value:dd.MM} - {CurrentShoppingList.EndDate.Value:dd.MM}";
        else
            StatusText = "רשימה קבועה (ללא תאריכים)";
    }

    #endregion

    #region Creation Wizard Navigation
    [RelayCommand]
    public void SelectRangeType(string rangeTypeStr)
    {
        if (Enum.TryParse(typeof(DateRangeType), rangeTypeStr, out var parsedRange))
        {
            SelectedRangeType = (DateRangeType)parsedRange;
            IsEmptyListTemp = false; UpdateVisibility();
        }
    }

    [RelayCommand]
    public void ToggleEmptyListMode()
    {
        IsEmptyListTemp = true; SelectedRangeType = (DateRangeType)(-1); UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        IsCustomRollingVisible = SelectedRangeType == DateRangeType.CustomRolling;
        IsSpecificDatesVisible = SelectedRangeType == DateRangeType.SpecificDates;
    }

    [RelayCommand] public void CancelSelection() => IsHeaderOpen = false;

    [RelayCommand]
    public async Task CreateNewListAsync()
    {
        string listName = await Application.Current.MainPage.DisplayPromptAsync("רשימה חדשה", "איך תרצה לקרוא לרשימה?", "המשך", "ביטול");
        if (string.IsNullOrWhiteSpace(listName)) return;

        _pendingNewListName = listName;
        _selectedAbstractListIdForCreation = null;
        IsListsMenuOpen = false; IsEmptyListTemp = false; SelectedRangeType = DateRangeType.Week;
        UpdateVisibility();
        IsHeaderOpen = true;
    }

    [RelayCommand]
    public async Task CreateListFromTemplateAsync(AbstractShoppingList template)
    {
        if (template == null) return;

        string listName = await Application.Current.MainPage.DisplayPromptAsync(
            "רשימה חדשה מתבנית", $"איך תרצה לקרוא לרשימה המבוססת על '{template.Title}'?", "המשך", "ביטול", $"{template.Title} - מתוכנן");
        if (string.IsNullOrWhiteSpace(listName)) return;

        _pendingNewListName = listName;
        _selectedAbstractListIdForCreation = template.Id;
        IsListsMenuOpen = false; IsEmptyListTemp = false; SelectedRangeType = DateRangeType.Week;
        UpdateVisibility();
        IsHeaderOpen = true;
    }

    [RelayCommand]
    public async Task CreateNewTemplateAsync()
    {
        string templateName = await Application.Current.MainPage.DisplayPromptAsync("שלד רשימה חדש", "הזן שם עבור תבנית הרשימה האבסטרקטית:", "צור", "ביטול");
        if (string.IsNullOrWhiteSpace(templateName)) return;

        var newTemplate = new AbstractShoppingList
        {
            Title = templateName.Trim(),
            CreatedAt = DateTime.Now
        };

        await _database.SaveAbstractShoppingListAsync(newTemplate);
        await LoadAllListsAsync();

        await SwitchToTemplateEditAsync(newTemplate);
    }

    [RelayCommand]
    public async Task DeleteTemplateAsync(AbstractShoppingList templateToDelete)
    {
        if (templateToDelete == null) return;
        if (await Application.Current.MainPage.DisplayAlert("מחיקת שלד", $"האם אתה בטוח שברצונך למחוק את תבנית השלד '{templateToDelete.Title}'?", "כן, מחק", "ביטול"))
        {
            await _database.DeleteAbstractShoppingListAsync(templateToDelete);
            await LoadAllListsAsync();
        }
    }
    [RelayCommand]
    public async Task ApplyAndCloseAsync()
    {
        if (SelectedRangeType == DateRangeType.SpecificDates && SpecificStartDate > SpecificEndDate)
        {
            await Application.Current.MainPage.DisplayAlert("שגיאה", "תאריך ההתחלה חייב להיות לפני תאריך הסיום.", "אישור");
            return;
        }

        IsHeaderOpen = false;
        DateTime? targetStartDate = DateTime.Today; DateTime? targetEndDate = DateTime.Today;

        if (IsEmptyListTemp) { targetStartDate = null; targetEndDate = null; }
        else
        {
            switch (SelectedRangeType)
            {
                case DateRangeType.Day: targetEndDate = DateTime.Today; break;
                case DateRangeType.Week: targetEndDate = DateTime.Today.AddDays(7); break;
                case DateRangeType.TwoWeeks: targetEndDate = DateTime.Today.AddDays(14); break;
                case DateRangeType.NextWeek: targetStartDate = DateTime.Today.AddDays(7); targetEndDate = DateTime.Today.AddDays(14); break;
                case DateRangeType.Month: targetEndDate = DateTime.Today.AddDays(30); break;
                case DateRangeType.CustomRolling: targetStartDate = DateTime.Today.AddDays(CustomOffsetDays); targetEndDate = targetStartDate.Value.AddDays(CustomDurationDays); break;
                case DateRangeType.SpecificDates: targetStartDate = SpecificStartDate.Date; targetEndDate = SpecificEndDate.Date; break;
            }
        }

        var newList = new SavedShoppingList { Title = _pendingNewListName, StartDate = targetStartDate, EndDate = targetEndDate, CreatedAt = DateTime.Now };
        await _database.SaveShoppingListAsync(newList);

        if (!IsEmptyListTemp || _selectedAbstractListIdForCreation.HasValue)
        {
            IsLoading = true; LoadingText = "מחלץ וממזג מצרכים...";
            try
            {
                // Delegate compilation payload build out to service with option abstract blueprint injection
                var compiledFlatSnapshot = await _builderService.BuildIngredientsFromScheduleAsync(
                    newList.Id,
                    IsEmptyListTemp ? null : targetStartDate,
                    IsEmptyListTemp ? null : targetEndDate,
                    _selectedAbstractListIdForCreation);

                await _database.SaveStaticShoppingListItemsAsync(newList.Id, compiledFlatSnapshot);
            }
            finally
            {
                IsLoading = false;
                _selectedAbstractListIdForCreation = null; // Flush assignment state pipeline context
            }
        }

        await LoadAllListsAsync();
        await SwitchListAsync(newList);
    }
    #endregion

    #region Standard Maintenance Commands

    // 1. פתיחת החלון והזנת הנתונים
    [RelayCommand]
    public void EditItemDisplay(object itemObj)
    {
        if (itemObj is not SavedShoppingListItem item) return;

        _itemBeingEdited = item;

        // מעבירים לחלון את הכמות, ואת הטקסט הנוכחי 
        EditModalQuantity = item.Quantity;
        EditModalText = Corrections.Phrase(item);
        EditModalNote = item.Note;

        IsEditDisplayModalOpen = true;
    }

    // 2. סגירת החלון בלי לשמור (ביטול)
    [RelayCommand]
    public void CloseEditDisplayModal()
    {
        IsEditDisplayModalOpen = false;
        _itemBeingEdited = null;
        EditModalText = string.Empty;
        EditModalNote = string.Empty;
    }

    // 3. שמירה: התיקון נזכר, וחל על כל הרשימות והתבניות
    [RelayCommand]
    public async Task SaveEditDisplayAsync()
    {
        var item = _itemBeingEdited;
        string newText = EditModalText?.Trim() ?? "";
        string newNote = EditModalNote?.Trim() ?? "";
        CloseEditDisplayModal();

        if (item == null) return;
        if (item.Note != newNote)
        {
            item.Note = newNote; // the note belongs to this one item, so it is saved on its own and never part of a correction
            await SaveStoredAsync(item);
        }

        string oldPhrase = Corrections.Phrase(item);
        if (newText.Length == 0 || Hebrew.Key(newText) == Hebrew.Key(oldPhrase)) return;

        if (!IsEditingTemplateMode && CurrentShoppingList is { IsShared: true })
        {
            // the cloud keys shared items by name, so a shared item keeps its name and only gets the new text
            item.CustomDisplay = newText;
            item.UpdateDisplayText();
            await _database.SaveShoppingListItemAsync(item);
            await PushToCloudAsync(item);
        }
        else
        {
            await _actionService.CorrectEverywhereAsync(oldPhrase, newText);
        }

        await GenerateListAsync();
    }

    /// <summary>Adds the typed line to the open list or template. The input is cleared first so the next item can be typed right away.</summary>
    [RelayCommand]
    public async Task AddTypedItemAsync()
    {
        if (string.IsNullOrWhiteSpace(FreeTextInput)) return;
        if (IsEditingTemplateMode ? CurrentAbstractTemplate == null : CurrentShoppingList == null || CurrentShoppingList.Id == -1) return;

        string text = FreeTextInput;
        FreeTextInput = string.Empty;

        await AddTypedLineAsync(text);
        await GenerateListAsync();
    }

    /// <summary>Parses a typed line, learns from it, and adds it to the open list or template (merged into the same product when it is already there).</summary>
    private async Task AddTypedLineAsync(string text)
    {
        var lexicon = Lexicon.Current;
        var line = IngredientParser.Parse(text, lexicon);
        if (string.IsNullOrWhiteSpace(line.Name)) return;

        if (line.NewUnit is { } word) // an unfamiliar first word: probably a typo of a known unit, otherwise a new unit
        {
            var close = lexicon.Suggest(word, Kind.Unit).Take(4).ToList();
            if (close.Count > 0 && await Prompts.ChooseAsync($"'{word}' לא מוכרת כיחידה. למה התכוונת?", "זו יחידה חדשה", close) is { } guess)
            {
                lexicon.Learn($"{word} {line.NameSurface}", $"{guess} {line.NameSurface}", Kind.Alias); // next time it is fixed automatically
                line = IngredientParser.Parse(text.Replace(word, guess), lexicon);
            }
            else lexicon.Learn(word, word, Kind.Unit);
        }

        var conversion = await ConversionForAsync(line);
        if (conversion == null) return;

        lexicon.Observe(line);
        var (quantity, unit) = Units.ToShopping(line.Quantity, line.Unit, conversion.AmountPerCup, lexicon.UnitLemma(conversion.BaseUnit)); // the list has no cups or spoons
        line = line with { Quantity = quantity, Unit = unit };
        if (IsEditingTemplateMode) await _actionService.AddToTemplateAsync(CurrentAbstractTemplate.Id, line, conversion.Category);
        else await PushToCloudAsync(await _actionService.AddAsync(CurrentShoppingList.Id, line, conversion.Category));
    }

    /// <summary>What the app knows about a product (category, what a cup weighs), or ask for its category once and remember it. Null when the user cancels.</summary>
    private async Task<Recipe_book.Models.Recipes.IngredientConversion?> ConversionForAsync(Parsed line)
    {
        var conversions = await _database.GetIngredientConversionsAsync();
        var known = conversions.FirstOrDefault(c => Hebrew.Key(c.Keyword) == Hebrew.Key(line.Name) && !string.IsNullOrWhiteSpace(c.Category));
        if (known != null) return known;

        var (chosen, remember) = (CategorySuggester.Obvious(line.Name), true);
        if (chosen == null)
        {
            var suggestions = CategorySuggester.Suggest(line.Name, conversions.Select(c => (c.Keyword, c.Category)));
            if (await Prompts.ChooseCategoryAsync(line.Name, suggestions) is not { } picked) return null;
            (chosen, remember) = picked;
        }

        var created = new Recipe_book.Models.Recipes.IngredientConversion
        {
            Keyword = line.Name, BaseUnit = Units.IsCookingMeasure(line.Unit) ? "מ״ל" : Units.Family(line.Unit), AmountPerCup = 0, Category = chosen,
        };
        if (remember) await _database.AddIngredientConversionAsync(created);
        return created;
    }

    private async Task PushToCloudAsync(SavedShoppingListItem item)
    {
        if (CurrentShoppingList is not { IsShared: true }) return;

        var authService = IPlatformApplication.Current.Services.GetService<IFirebaseAuthService>();
        await new FirestoreService().UpdateSharedListItemAsync(CurrentShoppingList.CloudId, new SharedCloudItemDto
        {
            DocumentId = item.Name.Replace("/", "_"),
            N = item.Name,
            Q = item.Quantity,
            U = item.Unit,
            C = item.Category,
            IsBought = item.IsBought,
            LastActionBy = authService?.GetCurrentUserId(),
            CD = item.CustomDisplay,
        });
    }

    [RelayCommand]
    public async Task GenerateListAsync()
    {
        GroupedShoppingItems.Clear();
        _master = new();

        if (IsEditingTemplateMode)
        {
            if (CurrentAbstractTemplate == null) return;
            var templateItems = await _database.GetItemsForAbstractListAsync(CurrentAbstractTemplate.Id);

            // Map Abstract items to SavedShoppingListItems so the XAML GUI requires zero configuration changes
            var mappedItems = templateItems.Select(i =>
            {
                var item = new SavedShoppingListItem
                {
                    Id = i.Id,
                    ListId = i.ListId,
                    Name = i.Name,
                    Quantity = i.Quantity,
                    Unit = i.Unit,
                    Note = i.Note,
                    Category = i.Category,
                    IsBought = false
                };

                item.UpdateDisplayText();

                return item;
            }).ToList();

            _master = mappedItems;
            Rebuild();
            return;
        }

        if (CurrentShoppingList == null || CurrentShoppingList.Id == -1) return;
        var items = await _database.GetItemsForShoppingListAsync(CurrentShoppingList.Id);
        _master = items;

        foreach (var item in items)
        {
            item.PropertyChanged += async (s, e) =>
            {
                if (e.PropertyName == nameof(SavedShoppingListItem.IsBought))
                {
                    await _database.SaveShoppingListItemAsync(item);

                    if (!_isSyncingFromCloud && CurrentShoppingList.IsShared)
                    {
                        var firestore = new FirestoreService();
                        var dto = new SharedCloudItemDto
                        {
                            DocumentId = item.Name.Replace("/", "_"),
                            N = item.Name,
                            Q = item.Quantity,
                            U = item.Unit,
                            C = item.Category,
                            IsBought = item.IsBought
                        };
                        await firestore.UpdateSharedListItemAsync(CurrentShoppingList.CloudId, dto);
                    }

                    if (BoughtMode != Keep) { await Task.Delay(300); Rebuild(); } // a short pause, so the tick is seen before the item moves
                }
            };
        }
        Rebuild();
    }

    [RelayCommand]
    public async Task AddManualItemAsync()
    {
        if (!IsEditingTemplateMode && (CurrentShoppingList == null || CurrentShoppingList.Id == -1)) return;
        if (IsEditingTemplateMode && CurrentAbstractTemplate == null) return;

        string itemName = await Application.Current.MainPage.DisplayPromptAsync("הוספת מצרך", "מה תרצה להוסיף?", "המשך", "ביטול");
        if (string.IsNullOrWhiteSpace(itemName)) return;
        itemName = itemName.Trim();

        string quantityStr = await Application.Current.MainPage.DisplayPromptAsync("כמות", $"כמה {itemName} להוסיף?", "הוסף", "ביטול", keyboard: Keyboard.Numeric);
        if (!double.TryParse(quantityStr, out double addedQty) || addedQty <= 0) return;

        await AddTypedLineAsync($"{addedQty.ToString(System.Globalization.CultureInfo.InvariantCulture)} {itemName}");
        await GenerateListAsync();
    }

    [RelayCommand]
    public async Task DeleteListAsync(SavedShoppingList listToDelete)
    {
        if (listToDelete == null) return;
        if (await Application.Current.MainPage.DisplayAlert("מחיקת רשימה", $"האם אתה בטוח שברצונך למחוק את '{listToDelete.Title}'?", "כן, מחק", "ביטול"))
        {
            if (listToDelete.IsShared && !string.IsNullOrEmpty(listToDelete.CloudId))
            {
                try
                {
                    var firestore = new FirestoreService();
                    var cloudList = await firestore.GetSharedListFromCloudAsync(listToDelete.CloudId);

                    if (cloudList != null)
                    {
                        var authService = IPlatformApplication.Current.Services.GetService<IFirebaseAuthService>();
                        string currentUid = authService?.GetCurrentUserId();

                        if (!string.IsNullOrEmpty(currentUid) && cloudList.PartnerUids.Contains(currentUid))
                        {
                            cloudList.PartnerUids.Remove(currentUid);

                            if (cloudList.PartnerUids.Count == 0)
                            {
                                await firestore.DeleteSharedListFromCloudAsync(listToDelete.CloudId);
                            }
                            else
                            {
                                await firestore.UpdateSharedListMetadataAsync(cloudList);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error handling cloud deletion: {ex.Message}");
                }
            }

            await _database.DeleteShoppingListAsync(listToDelete);
            await LoadAllListsAsync();
            if (CurrentShoppingList?.Id == listToDelete.Id) await InitializeAutoLoadAsync();
        }
    }

    [RelayCommand]
    public async Task ClearBoughtItemsAsync()
    {
        if (await Application.Current.MainPage.DisplayAlert("איפוס קניות", "האם אתה בטוח שברצונך לנקות את כל הסימונים מהרשימה?", "כן, נקה הכל", "ביטול"))
        {
            foreach (var group in GroupedShoppingItems)
            {
                foreach (var item in group)
                {
                    if (item.IsBought)
                    {
                        item.IsBought = false; 
                    }
                }
            }
        }
    }

    [RelayCommand]
    public async Task RenameListAsync(SavedShoppingList listToRename)
    {
        if (listToRename == null) return;
        string newName = await Application.Current.MainPage.DisplayPromptAsync("שינוי שם רשימה", "הזן שם חדש לרשימה:", "שמור", "ביטול", listToRename.Title, maxLength: 40);
        if (!string.IsNullOrWhiteSpace(newName) && newName != listToRename.Title)
        {
            listToRename.Title = newName.Trim();
            await _database.SaveShoppingListAsync(listToRename);
            if (CurrentShoppingList?.Id == listToRename.Id) OnPropertyChanged(nameof(CurrentShoppingList));
            await LoadAllListsAsync();
        }
    }
    #endregion

    #region Merge Commands Logic
    [RelayCommand]
    public void OpenMergeMode()
    {
        MergeableLists.Clear();
        foreach (var list in SavedLists) MergeableLists.Add(new SelectableListDto { List = list, IsSelected = false });
        IsListsMenuOpen = false; IsMergeModeActive = true;
    }

    [RelayCommand] public void CancelMerge() => IsMergeModeActive = false;

    [RelayCommand]
    public async Task ConfirmMergeAsync()
    {
        var selectedLists = MergeableLists.Where(l => l.IsSelected).Select(l => l.List).ToList();
        if (selectedLists.Count < 2) { await Application.Current.MainPage.DisplayAlert("שגיאה", "יש לבחור לפחות 2 רשימות למיזוג.", "אישור"); return; }

        string newListName = await Application.Current.MainPage.DisplayPromptAsync("רשימה ממוזגת", "איך לקרוא לרשימה הממוזגת החדשה?", "המשך", "ביטול");
        if (string.IsNullOrWhiteSpace(newListName)) return;

        IsMergeModeActive = false;
        var newList = new SavedShoppingList { Title = newListName, CreatedAt = DateTime.Now };
        await _database.SaveShoppingListAsync(newList);

        // Delegate static collection flattening and merging out to Action Service
        await _actionService.MergeListsAsync(newList.Id, selectedLists);

        await LoadAllListsAsync();
        await SwitchListAsync(newList);
        await Application.Current.MainPage.DisplayAlert("הצלחה!", "הרשימות מוזגו בהצלחה לרשימה אחת מאוחדת וקבועה.", "מעולה");
    }
    #endregion

    #region Share Pipeline Delegation

    [RelayCommand]
    public async Task ShareListAsync()
    {
        if (GroupedShoppingItems == null || !GroupedShoppingItems.Any()) { await Application.Current.MainPage.DisplayAlert("רשימה ריקה", "אין מצרכים ברשימה לשתף.", "אישור"); return; }
        string shareOption = await Application.Current.MainPage.DisplayActionSheet("איך תרצה לשתף את הרשימה?", "ביטול", null, "טקסט רגיל", "קישור לאפליקציה");
        if (shareOption == "ביטול" || string.IsNullOrEmpty(shareOption)) return;

        IsLoading = true; LoadingText = "מכין שיתוף...";
        try
        {
            await _actionService.ExecuteSharePipelineAsync(CurrentShoppingList, GroupedShoppingItems, shareOption);

            // Attaches the real-time cloud listener for the creator immediately after sharing
            if (CurrentShoppingList.IsShared)
            {
                await SwitchListAsync(CurrentShoppingList);
            }
        }
        finally { IsLoading = false; }
    }
    #endregion
}



public partial class SelectableListDto : ObservableObject
{
    public SavedShoppingList List { get; set; }

    [ObservableProperty]
    private bool isSelected;
}
