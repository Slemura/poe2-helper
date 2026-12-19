namespace PoeHelper.Domain.Crafting;

// Whetstones to the 20% cap: +5% each on a white weapon, +2% on a magic one, +1% on a rare one.
public sealed record QualityAdvice(double Current, int Whetstones, double Gain);

// One more rune of this kind in an empty socket.
public sealed record RuneAdvice(Socketable Rune, double Gain);

// The best affixes the item level allows, three of each side, around the fractured mods.
public sealed record WeaponCeiling(double Dps, IReadOnlyList<AffixMod> Mods);

internal static class WeaponExtras
{
    private const int MaxRunes = 3;
    private const int MaxCandidates = 10;

    public static QualityAdvice? Quality(CraftItem item, WeaponDps dps, WeaponEffect mods, DpsView view, double current)
    {
        if (dps.Quality >= WeaponDps.MaxQuality)
            return null;
        var step = item.Rarity switch { "Normal" => 5, "Magic" => 2, _ => 1 };
        var gain = dps.Of(mods, view, WeaponDps.MaxQuality) - current;
        return gain < 0.5 ? null : new QualityAdvice(dps.Quality, (int)Math.Ceiling((WeaponDps.MaxQuality - dps.Quality) / step), gain);
    }

    public static IReadOnlyList<RuneAdvice> Runes(ModPool pool, WeaponProperties weapon, WeaponDps dps, WeaponEffect mods, DpsView view, double current)
    {
        if (weapon.Sockets == 0)
            return [];
        return pool.Socketables
            .Select(r => new RuneAdvice(r, dps.Of(mods.Plus(WeaponEffect.Of(r.Text.Split(" / "), RollPick.Current)), view) - current))
            .Where(r => r.Gain >= 0.5)
            .OrderByDescending(r => r.Gain).ThenBy(r => r.Rune.Level)
            .DistinctBy(r => r.Rune.Text)
            .Take(MaxRunes).ToList();
    }

    public static WeaponCeiling? Ceiling(CraftAnalysis analysis, WeaponDps dps, DpsView view)
    {
        var item = analysis.Item;
        var fixedMods = item.Mods.Where(m => m.Origin == ModOrigin.Fractured).ToList();
        var fixedEffect = WeaponDps.Effect(fixedMods, RollPick.Current);
        var taken = analysis.Mods.Where(i => fixedMods.Contains(i.Mod) && i.Match != null).SelectMany(i => i.Match!.Families).ToHashSet();
        var start = dps.Of(fixedEffect, view);
        // Candidates are ranked on the item as it is: on a bare base attack speed or increased elemental damage
        // multiply nothing and would never be picked.
        var current = WeaponDps.Effect(item.Mods, RollPick.Current);
        var now = dps.Of(current, view);
        var (prefixes, suffixes) = CraftAnalysis.Slots(item with { Rarity = "Rare" });
        List<AffixMod> Side(AffixKind kind) => analysis.Pool.Normal
            .Where(m => m.Kind == kind && m.Weight != null && m.Level <= item.ItemLevel && !m.SharesFamily(taken))
            .GroupBy(m => m.LadderKey).Select(g => g.MinBy(m => m.Tier)!)
            .Select(m => (Mod: m, Gain: dps.Of(current.Plus(WeaponEffect.Of(m, RollPick.Average)), view) - now))
            .Where(x => x.Gain > 0).OrderByDescending(x => x.Gain).Take(MaxCandidates).Select(x => x.Mod).ToList();
        var pre = Sets(Side(AffixKind.Prefix), prefixes - fixedMods.Count(m => m.Kind == AffixKind.Prefix));
        var suf = Sets(Side(AffixKind.Suffix), suffixes - fixedMods.Count(m => m.Kind == AffixKind.Suffix));
        (double Dps, List<AffixMod> Mods) best = (start, []);
        foreach (var p in pre)
            foreach (var s in suf)
            {
                var mods = p.Concat(s).ToList();
                var value = dps.Of(fixedEffect.Plus(WeaponEffect.Sum(mods.Select(m => WeaponEffect.Of(m, RollPick.Average)))), view);
                if (value > best.Dps)
                    best = (value, mods);
            }
        return best.Mods.Count == 0 ? null : new WeaponCeiling(best.Dps, best.Mods);
    }

    // Every set of up to `size` mods with no family twice.
    private static List<List<AffixMod>> Sets(List<AffixMod> mods, int size)
    {
        var result = new List<List<AffixMod>> { new() };
        if (size <= 0)
            return result;
        for (var i = 0; i < mods.Count; i++)
            foreach (var rest in Sets(mods.Skip(i + 1).ToList(), size - 1))
                if (!rest.Any(r => r.SharesFamily(mods[i].Families)))
                    result.Add([mods[i], .. rest]);
        return result;
    }
}
