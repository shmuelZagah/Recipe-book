using SQLite;

namespace Recipe_book.Ingredients;

/// <summary>A lexicon form the user taught the app. One row per spelling, saved in the app's SQLite database.</summary>
public class LearnedForm
{
    [PrimaryKey]
    public string Id { get; set; } = "";
    public string Surface { get; set; } = "";
    public string Lemma { get; set; } = "";
    public Kind Kind { get; set; }
    public bool Plural { get; set; }

    public static LearnedForm From(Form form) => new()
    {
        Id = $"{form.Kind}:{Hebrew.Key(form.Surface)}", Surface = form.Surface, Lemma = form.Lemma, Kind = form.Kind, Plural = form.Plural,
    };

    public Form ToForm() => new(Surface, Lemma, Kind, Plural);
}
