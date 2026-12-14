using System.Globalization;
using System.Text.RegularExpressions;

namespace PoeHelper.App.Formatting;

public static class CraftText
{
    public static string Percent(double p) =>
        (p * 100).ToString(p is > 0 and < 0.1 ? "0.0" : "0", CultureInfo.InvariantCulture) + "%";

    // "в 1.5 раза", "в 3 раза", "в 505 раз".
    public static string Times(double ratio)
    {
        var text = ratio.ToString(ratio < 10 ? "0.#" : "0", CultureInfo.InvariantCulture);
        if (text.Contains('.'))
            return UiText.Format(Strings.Craft_TimesFraction, text);
        var k = long.Parse(text, CultureInfo.InvariantCulture);
        return UiText.Format(Strings.Craft_Times, text, k % 10 is >= 2 and <= 4 && k % 100 is < 12 or > 14 ? Strings.Craft_TimesFew : Strings.Craft_TimesMany);
    }

    public static string Plural(int n, string one, string few, string many) =>
        (n % 10, n % 100) switch
        {
            (1, not 11) => one,
            ( >= 2 and <= 4, not (>= 12 and <= 14)) => few,
            _ => many,
        };

    // Ending after "попыт": попытка / попытки / попыток.
    public static string AttemptsEnding(int n) =>
        (n % 100) is >= 11 and <= 14 ? Strings.Plural_AttemptsMany : (n % 10) switch { 1 => Strings.Plural_AttemptsOne, >= 2 and <= 4 => Strings.Plural_AttemptsFew, _ => Strings.Plural_AttemptsMany };

    // "+# to maximum Life" -> "maximum Life".
    public static string ShortTemplate(string template)
    {
        var text = Regex.Replace(template, @"^[+\-]?#%?\s*(to\s+)?", "");
        return text.Length > 0 ? text : template;
    }

    // "T10 +15 to maximum Life", without tier ranges.
    public static string ShortMod(CraftMod mod)
    {
        mod = CraftLocal.Of(mod);
        if (mod.Name == null)
            return mod.Kind == AffixKind.Prefix ? Strings.Item_HiddenPrefix : Strings.Item_HiddenSuffix;
        var lines = mod.Lines.Select(l => Regex.Replace(l, @"\(-?[\d.]+[–-]-?[\d.]+\)", ""));
        return (mod.Tier is { } t ? $"T{t} " : "") + string.Join(" / ", lines);
    }

    public static string RarityLabel(string rarity) => rarity switch
    {
        "Rare" => Strings.Rarity_Rare,
        "Magic" => Strings.Rarity_Magic,
        _ => Strings.Rarity_Normal,
    };
}
