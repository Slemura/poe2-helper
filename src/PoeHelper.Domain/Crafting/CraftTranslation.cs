using System.Text.RegularExpressions;

namespace PoeHelper.Domain.Crafting;

// A craft item copied from a non-English client keeps its mod names and lines in that language. poe2db lists the same
// mods in the same order on its page in every language, so the local page finds the mod and the English page at the
// same place gives its name and text, with the item's rolled values put in. A mod not found stays as it is, and the
// analysis shows it as unknown.
public static partial class CraftTranslation
{
    public static CraftItem Translate(CraftItem item, ModPool local, ModPool english)
    {
        var mods = item.Mods.Select(m => Translate(m, local, english)).ToList();
        // The weapon's shown damage was read with these mods: they are worked back out of it in English.
        var weapon = item.Weapon is { } w && ReferenceEquals(w.ShownMods, item.Mods) ? w with { ShownMods = mods } : item.Weapon;
        return item with { Mods = mods, Weapon = weapon };
    }

    public static CraftMod Translate(CraftMod mod, ModPool local, ModPool english)
    {
        if (Pair(mod, local, english) is not { } en)
            return mod;
        return mod with { Name = mod.Name == null ? null : en.Name, Lines = Lines(mod.Lines, en.Text) };
    }

    // The local mod by text (names may be inflected for the base: "Графский" / "Графские"), then by name; the English
    // one at the same place, if the two pages agree there.
    private static AffixMod? Pair(CraftMod mod, ModPool local, ModPool english)
    {
        var template = mod.Lines.Count > 0 ? ModPages.Template(string.Join(" / ", mod.Lines)) : null;
        foreach (var (mine, theirs) in Sections(mod.Origin, local, english))
        {
            var kind = Enumerable.Range(0, mine.Count).Where(i => mine[i].Kind == mod.Kind).ToList();
            var byText = template == null ? [] : kind.Where(i => mine[i].Template == template).ToList();
            var named = mod.Name == null ? [] : kind.Where(i => string.Equals(mine[i].Name, mod.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            var found = byText.Count > 0 ? byText : named;
            if (found.Count == 0)
                continue;
            if (byText.Count > 1 && byText.Intersect(named).ToList() is { Count: > 0 } both)
                found = both;
            var i = found.FirstOrDefault(i => mine[i].Tier == mod.Tier, found[0]);
            return i < theirs.Count && Same(mine[i], theirs[i]) ? theirs[i] : null;
        }
        return null;
    }

    private static IEnumerable<(IReadOnlyList<AffixMod>, IReadOnlyList<AffixMod>)> Sections(ModOrigin origin, ModPool local, ModPool english)
    {
        var normal = (local.Normal, english.Normal);
        var essence = (local.Essence, english.Essence);
        var desecrated = (local.Desecrated, english.Desecrated);
        return origin switch
        {
            ModOrigin.Desecrated => [desecrated, normal, essence],
            ModOrigin.Essence => [essence, normal, desecrated],
            _ => [normal, essence, desecrated],
        };
    }

    private static bool Same(AffixMod a, AffixMod b) =>
        a.Kind == b.Kind && a.Level == b.Level && a.Weight == b.Weight && a.Families.SequenceEqual(b.Families);

    // poe2db text "+(47–50) to Spirit" with the item's "+50(47-50) к духу" -> "+50(47-50) to Spirit".
    private static IReadOnlyList<string> Lines(IReadOnlyList<string> local, string englishText)
    {
        var english = englishText.Split(" / ");
        if (english.Length != local.Count)
            return english;
        return english.Select((line, i) => WithValues(local[i], line)).ToList();
    }

    // The item's values in the other language's line, in order; the line as is when the counts differ.
    public static string WithValues(string local, string english)
    {
        var values = Value().Matches(local).Select(m => m.Value).ToList();
        if (values.Count != Value().Matches(english).Count)
            return english;
        var n = 0;
        return Value().Replace(english, _ => values[n++]);
    }

    // A rolled value with its range ("50(47-50)"), a bare range ("(47–50)") or a bare number.
    [GeneratedRegex(@"\d+(?:\.\d+)?(?:\([^()]*\))?|\([^()]*\d[^()]*\)")]
    private static partial Regex Value();
}
