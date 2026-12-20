namespace Recipe_book.Helpers;

/// <summary>The few questions the ingredient code asks the user, in one place so services and view models do not talk to the UI themselves.</summary>
public static class Prompts
{
    /// <summary>Lets the user pick one of the options. Null when they press the cancel button.</summary>
    public static async Task<string?> ChooseAsync(string question, string cancel, IEnumerable<string> options)
    {
        var choice = await Application.Current.MainPage.DisplayActionSheet(question, cancel, null, options.ToArray());
        return string.IsNullOrEmpty(choice) || choice == cancel ? null : choice;
    }

    /// <summary>
    /// Asks which category a product belongs to, with the likely ones on top. Null when the user cancels.
    /// <c>Remember</c> is false when they skipped the question, so the product is placed under "כללי" without being saved.
    /// </summary>
    public static async Task<(string Category, bool Remember)?> ChooseCategoryAsync(string product, IReadOnlyList<string> suggestions)
    {
        var page = new Recipe_book.Views.Pages.CategoryPickerPage(product, suggestions);
        await Application.Current.MainPage.Navigation.PushModalAsync(page);
        return await page.Result;
    }

    /// <summary>Asks for a text or a number. Null or empty when the user cancels.</summary>
    public static Task<string> AskAsync(string title, string message, string initialValue = "", bool numeric = false) =>
        Application.Current.MainPage.DisplayPromptAsync(title, message, "שמור", "דלג", keyboard: numeric ? Keyboard.Numeric : Keyboard.Default, initialValue: initialValue);
}
