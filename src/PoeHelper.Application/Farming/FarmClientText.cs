using PoeHelper.Application.Pricing;

namespace PoeHelper.Application.Farming;

// A waystone or tablet copied from a non-English client: checked in English, shown in the client's language.
public static class FarmClientText
{
    // English labels, bases and mod lines; lines the locale does not know stay as they are.
    public static string ToEnglish(string text, FarmLocale locale)
    {
        var lines = ClientText.ToEnglishLabels(text).Split('\n');
        for (var i = 0; i < lines.Length; i++)
            if (locale.English(lines[i].TrimEnd()) is { } english)
                lines[i] = english;
        return string.Join("\n", lines);
    }

    // The verdict with the item's own mod lines, base name and the client's names in its messages.
    public static FarmVerdict Localize(FarmVerdict verdict, string localText, FarmLocale locale)
    {
        var raw = localText.Replace("\r", "").Split('\n');
        var labelled = ClientText.ToEnglishLabels(localText).Split('\n');
        var baseType = Enumerable.Range(0, Math.Min(raw.Length, labelled.Length))
            .Where(i => labelled[i].TrimEnd() == verdict.BaseType).Select(i => raw[i].TrimEnd()).FirstOrDefault() ?? verdict.BaseType;
        // Mod lines with English labels only: the same mods in the same order as the checked text.
        var texts = CraftItem.Parse(string.Join("\n", labelled))?.Mods.Select(m => FarmVerdict.ShownText(m.Lines)).ToList() ?? [];

        IReadOnlyList<FarmItemMod> Mods(IReadOnlyList<FarmItemMod> mods) =>
            mods.Count == texts.Count ? mods.Select((m, i) => m with { Text = texts[i] }).ToList() : mods;
        FarmPartResult Part(FarmPartResult part) =>
            part with { Problems = part.Problems.Select(Phrase).ToList(), Mods = Mods(part.Mods) };
        Phrase Phrase(Phrase phrase) => Domain.Common.Phrase.Of(phrase.Key, phrase.Args.Select(Arg).ToArray());
        object Arg(object arg) => arg switch
        {
            Phrase nested => Phrase(nested),
            string text => ClientText.RussianProperties.GetValueOrDefault(text) ?? Line(text),
            _ => arg,
        };
        // A mod text "a / b" from the verdict, line by line.
        string Line(string text) => string.Join(" / ", text.Split(" / ").Select(l => locale.Local(l) ?? l));

        var best = verdict.Best == null ? null : Part(verdict.Best);
        return verdict with
        {
            BaseType = baseType,
            Best = best,
            Parts = verdict.Parts.Select(p => ReferenceEquals(p, verdict.Best) ? best! : Part(p)).ToList(),
            Mods = Mods(verdict.Mods),
        };
    }
}
