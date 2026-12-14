namespace PoeHelper.App.Formatting;

// What the craft tab shows of a mod: in the game client's language when its poe2db page is loaded (ModLocale),
// in English otherwise. Computations keep the English mods.
public static class CraftLocal
{
    private static ModLocale? _current;

    public static ModLocale? Current
    {
        get => _current;
        set
        {
            _current = value;
            // Mod texts inside step phrases ("takes the lord slot: ...").
            GameNames.ModText = value == null ? null : value.TextOf;
        }
    }

    // A catalog section with its Russian title.
    public static SourceGroup Group(string key)
    {
        var group = AffixSources.Category(key);
        return group with { Label = PhraseText.Section(key, group.Label) };
    }

    public static string Text(AffixMod mod) => Current?.Of(mod).Text ?? mod.Text;
    public static string Name(AffixMod mod) => Current?.Of(mod).Name ?? mod.Name;
    public static string Template(AffixMod mod) => Current?.Of(mod).Template ?? mod.Template;
    public static CraftMod Of(CraftMod mod) => mod.Name == null || Current == null ? mod : Current.Of(mod);
}
