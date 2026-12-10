namespace PoeHelper.Application.Text;

// Item names (currencies, omens, essences) and mod texts in the game client's language, for what the app shows. Set
// for the Russian client; everything is shown as is otherwise. A step label "Exalted Orb + Greater Exaltation" is
// translated part by part, a short omen name through its full one ("Omen of Greater Exaltation").
public static class GameNames
{
    public static LocalNames? Names { get; set; }
    public static Func<string, string?>? ModText { get; set; }

    public static string Of(string text)
    {
        if (Names == null && ModText == null)
            return text;
        if (Names?.LocalItem(text) is { } local)
            return local;
        if (ModText?.Invoke(text) is { } mod)
            return mod;
        if (Names != null && text.Contains(" + ", StringComparison.Ordinal))
            return string.Join(" + ", text.Split(" + ").Select(p => Names.LocalItem(p) ?? Names.LocalItem("Omen of " + p) ?? p));
        return text;
    }
}
