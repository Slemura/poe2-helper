namespace PoeHelper.Domain.Crafting;

// Mod names and texts in the game client's language for the craft tab. The craft is still computed on the English
// poe2db page (essence and currency names are English there); only what is shown comes from the local page, at the
// same place in the same section.
public sealed class ModLocale
{
    private readonly Dictionary<string, AffixMod> _local = [];
    private readonly Dictionary<string, string> _texts = [];
    private readonly ModPool _english;
    private readonly ModPool _localPool;

    public ModLocale(ModPool english, ModPool local)
    {
        (_english, _localPool) = (english, local);
        Pair(english.Normal, local.Normal);
        Pair(english.Desecrated, local.Desecrated);
        Pair(english.Essence, local.Essence);
        Pair(english.Others, local.Others);
    }

    public int Count => _local.Count;

    // A poe2db mod text ("+(47–50) to Spirit") in the local language, null when not on the page.
    public string? TextOf(string englishText) => _texts.GetValueOrDefault(englishText);

    public AffixMod Of(AffixMod english) => _local.GetValueOrDefault(Key(english), english);

    // An item mod (parsed or rolled in the sandbox) with the local name and lines, its rolled values kept.
    public CraftMod Of(CraftMod english) => CraftTranslation.Translate(english, _english, _localPool);

    private void Pair(IReadOnlyList<AffixMod> english, IReadOnlyList<AffixMod> local)
    {
        for (var i = 0; i < Math.Min(english.Count, local.Count); i++)
            if (english[i].Kind == local[i].Kind && english[i].Level == local[i].Level && english[i].Weight == local[i].Weight &&
                english[i].Families.SequenceEqual(local[i].Families))
            {
                _local.TryAdd(Key(english[i]), local[i]);
                _texts.TryAdd(english[i].Text, local[i].Text);
            }
    }

    private static string Key(AffixMod m) => $"{m.Source}|{m.Category}|{m.LadderKey}|{m.Tier}|{m.Level}|{m.Name}";
}
