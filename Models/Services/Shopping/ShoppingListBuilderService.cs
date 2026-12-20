using Recipe_book.Helpers;
using Recipe_book.Ingredients;
using Recipe_book.Models.Recipes;
using Recipe_book.Models.Shopping;

namespace Recipe_book.Services.Shopping;

/// <summary>
/// Compiles the shopping list of the scheduled meals (on top of an optional template) with the same parser and merger as the list screen,
/// so a line means the same thing whether it was typed or came from a recipe.
/// </summary>
public class ShoppingListBuilderService
{
    private readonly RecipesDatabase _database;

    public ShoppingListBuilderService(RecipesDatabase database) => _database = database;

    public async Task<List<SavedShoppingListItem>> BuildIngredientsFromScheduleAsync(int listId, DateTime? startDate, DateTime? endDate, int? abstractListId = null)
    {
        var lex = Lexicon.Current;
        var items = new List<SavedShoppingListItem>();
        var catalog = new Catalog(await _database.GetIngredientConversionsAsync(), lex);

        // the list has no cups or spoons: they are turned into grams (by what a cup of this ingredient weighs) or millilitres
        void Add(double quantity, string? unit, string name, string? category)
        {
            var conversion = catalog.Exact(name) ?? catalog.Head(name);
            var (amount, shoppingUnit) = Units.ToShopping(quantity, lex.UnitLemma(unit), conversion?.AmountPerCup ?? 0, lex.UnitLemma(conversion?.BaseUnit));
            ShoppingMerger.Add(items, new Parsed(amount, shoppingUnit, name, name, true), lex,
                () => new SavedShoppingListItem { ListId = listId, Category = string.IsNullOrWhiteSpace(category) ? "כללי" : category });
        }

        if (abstractListId is int templateId)
            foreach (var item in await _database.GetItemsForAbstractListAsync(templateId)) Add(item.Quantity, item.Unit, item.Name?.Trim() ?? "", item.Category);

        if (startDate.HasValue && endDate.HasValue)
        {
            var skipped = new HashSet<string>(); // names the user declined to define: ask once, not once per meal

            foreach (var meal in await _database.GetScheduledMealsAsync(startDate.Value, endDate.Value))
            {
                var recipe = await _database.GetRecipeAsync(meal.RecipeId);
                if (recipe == null) continue;

                foreach (var ingredient in await _database.GetIngredientsAsync(meal.RecipeId) ?? new())
                {
                    if (string.IsNullOrWhiteSpace(ingredient.Name) || ingredient.Quantity == null) continue;
                    if (await ResolveAsync(recipe, ingredient, catalog, skipped) is { } line) Add(line.Quantity, line.Unit, line.Name, line.Category);
                }
            }
        }

        items.ForEach(item => Round(item, lex));
        return items;
    }

    private record Line(double Quantity, string Unit, string Name, string Category);

    /// <summary>One recipe ingredient as a list line: its known name and category. Null when the user skips it.</summary>
    private async Task<Line?> ResolveAsync(Recipe recipe, Ingredient ingredient, Catalog catalog, HashSet<string> skipped)
    {
        var lex = Lexicon.Current;
        var name = IngredientParser.Product(lex.Rewrite(ingredient.Name.Trim()).Split(' ', StringSplitOptions.RemoveEmptyEntries), lex).Surface;
        var unit = lex.UnitLemma(ingredient.Unit);
        if (skipped.Contains(Hebrew.Key(name))) return null;

        var conversion = catalog.Exact(name);
        bool known = conversion != null;
        conversion ??= catalog.Head(name);
        if (conversion == null)
        {
            conversion = await AskAsync(recipe, ingredient, name, unit, catalog);
            known = conversion != null; // the user just named it
        }
        if (conversion == null) { skipped.Add(Hebrew.Key(name)); return null; }

        // a weight or volume adds up under the ingredient's own name ("בצל סגול" + "בצל"), a count keeps the name it was written with
        if (known || Units.IsMeasure(unit)) name = conversion.Keyword;
        var category = string.IsNullOrWhiteSpace(conversion.Category) ? "כללי" : conversion.Category;
        return new Line(ingredient.Quantity!.Value, unit, name, $"{name} {unit}".Contains("שימורים") ? "שימורים" : category);
    }

    /// <summary>The name is not a known ingredient: offer the close ones, or define it.</summary>
    private async Task<IngredientConversion?> AskAsync(Recipe recipe, Ingredient ingredient, string name, string unit, Catalog catalog)
    {
        var close = Lexicon.Current.Suggest(name, Kind.Product).Select(catalog.Exact).OfType<IngredientConversion>().Select(c => c.Keyword).Distinct().Take(4).ToList();
        if (close.Count > 0 && await Prompts.ChooseAsync($"במתכון '{recipe.Title}' כתבת '{name}'. למה התכוונת?", "מצרך חדש", close) is { } chosen)
        {
            await RenameAsync(ingredient, chosen);
            return catalog.Exact(chosen);
        }

        var finalName = await Prompts.AskAsync("מצרך חדש", $"במתכון '{recipe.Title}' כתבת '{name}'. איך תרצה לקרוא לזה במערכת?", name);
        if (string.IsNullOrWhiteSpace(finalName)) return null;
        if (finalName != name) await RenameAsync(ingredient, finalName);

        var category = CategorySuggester.Obvious(finalName);
        if (category == null)
        {
            var suggestions = CategorySuggester.Suggest(finalName, catalog.All.Select(c => (c.Keyword, c.Category)));
            if (await Prompts.ChooseCategoryAsync(finalName, suggestions) is not { } picked) return null;
            category = picked.Category;
        }

        double gramsPerCup = 0;
        if (Units.IsCookingMeasure(unit)) double.TryParse(await Prompts.AskAsync("משקל המצרך", $"כמה גרם שוקלת כוס אחת של '{finalName}'?", numeric: true), out gramsPerCup);

        var conversion = new IngredientConversion
        {
            Keyword = finalName,
            BaseUnit = gramsPerCup > 0 ? "גרם" : unit is "גרם" or "מ״ל" ? unit : Units.None,
            AmountPerCup = gramsPerCup,
            Category = category,
        };
        await _database.AddIngredientConversionAsync(conversion);
        catalog.Add(conversion);
        Lexicon.Current.Learn(finalName, finalName, Kind.Product);
        return conversion;
    }

    /// <summary>Renames the ingredient here or in every recipe, and remembers the spelling so the same typo is fixed on the way in next time.</summary>
    private async Task RenameAsync(Ingredient current, string newName)
    {
        var oldName = current.Name.Trim();
        Lexicon.Current.Learn(oldName, newName, Kind.Alias);

        bool everywhere = await Prompts.ChooseAsync($"לשנות את '{oldName}' ל-'{newName}' רק כאן או בכל המתכונים?", "רק במתכון הזה", new[] { "בכל המתכונים שלי" }) != null;
        IEnumerable<Ingredient> targets = everywhere ? await _database.GetIngredientsByNameAsync(oldName) : new[] { current };
        foreach (var ingredient in targets)
        {
            ingredient.Name = newName;
            await _database.SaveIngredientAsync(ingredient);
        }
        current.Name = newName;
    }

    /// <summary>Shopping amounts are whole: weights and volumes go up to the next 10, counts to the next whole number.</summary>
    private static void Round(SavedShoppingListItem item, Lexicon lex)
    {
        var (amount, family) = Units.ToBase(item.Quantity, lex.UnitLemma(item.Unit));
        amount = family is "גרם" or "מ״ל" ? Math.Ceiling(amount / 10) * 10 : Math.Ceiling(amount);
        (item.Quantity, var unit) = Units.Humanize(amount, family);
        item.Unit = unit == Units.None ? "" : unit;
        item.UpdateDisplayText();
    }

    /// <summary>The known ingredients, found by any spelling of their name (plural, singular, learned corrections).</summary>
    private sealed class Catalog
    {
        private readonly Dictionary<string, IngredientConversion> _byKey = new();
        private readonly Lexicon _lex;

        public Catalog(IEnumerable<IngredientConversion> conversions, Lexicon lex)
        {
            _lex = lex;
            foreach (var conversion in conversions) Add(conversion);
        }

        public void Add(IngredientConversion conversion)
        {
            foreach (var key in _lex.Keys(conversion.Keyword)) _byKey.TryAdd(key, conversion);
        }

        public IEnumerable<IngredientConversion> All => _byKey.Values.Distinct();

        public IngredientConversion? Exact(string name) =>
            _lex.Keys(name).Select(key => _byKey.GetValueOrDefault(key)).FirstOrDefault(c => c != null);

        /// <summary>The ingredient a longer name starts with: "בצל סגול" -> "בצל" (but never "חלבון ביצה" -> "ביצה").</summary>
        public IngredientConversion? Head(string name)
        {
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return Enumerable.Range(1, Math.Max(words.Length - 1, 0)).Reverse()
                             .Select(count => Exact(string.Join(' ', words.Take(count)))).FirstOrDefault(c => c != null);
        }
    }
}
