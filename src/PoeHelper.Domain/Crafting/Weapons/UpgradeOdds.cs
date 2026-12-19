namespace PoeHelper.Domain.Crafting;

public enum UpgradeCurrency { Transmutation, Augmentation, Regal, Exalted }

// One orb adding one mod. Ladder: any tier of the mod; BestTier: the tier shown. OrbTier 1 or 2 (Greater, Perfect) when
// that orb raises the best tier's odds (it skips low-level mods); PerHitGain: the average gain over the tiers it can roll.
public sealed record SlotOdds(UpgradeCurrency Currency, double Ladder, double BestTier, int OrbTier, double OrbBestTier, double PerHitGain);

internal static class UpgradeOdds
{
    // poe2db currency pages: Exalted/Regal Greater 35, Perfect 50; Augmentation/Transmutation Greater 44, Perfect 70.
    private static readonly (int Tier, int Min)[] RareOrbLevels = [(1, 35), (2, 50)];
    private static readonly (int Tier, int Min)[] MagicOrbLevels = [(1, 44), (2, 70)];

    // The orb that adds one mod to this item and the slots it fills: a white item becomes magic, a magic one with that
    // side taken becomes rare.
    public static (UpgradeCurrency Currency, int Prefixes, int Suffixes) Adder(CraftItem item, AffixKind kind)
    {
        var rare = CraftAnalysis.Slots(item with { Rarity = "Rare" });
        return item.Rarity switch
        {
            "Normal" => (UpgradeCurrency.Transmutation, 1, 1),
            "Magic" when !item.Mods.Any(m => m.Kind == kind) => (UpgradeCurrency.Augmentation, 1, 1),
            "Magic" => (UpgradeCurrency.Regal, rare.Prefixes, rare.Suffixes),
            _ => (UpgradeCurrency.Exalted, rare.Prefixes, rare.Suffixes),
        };
    }

    public static bool HasSlot(CraftItem item, AffixKind kind)
    {
        var (_, prefixes, suffixes) = Adder(item, kind);
        return item.Mods.Count(m => m.Kind == kind) < (kind == AffixKind.Prefix ? prefixes : suffixes);
    }

    // Null: the orb has no room for the mod, or the mod cannot roll (taken family, weight unknown).
    public static SlotOdds? For(CraftItem item, ModPool pool, AffixMod mod, Func<AffixMod, double> gain)
    {
        if (!HasSlot(item, mod.Kind))
            return null;
        var (currency, prefixes, suffixes) = Adder(item, mod.Kind);
        bool Free(AffixKind kind) => item.Mods.Count(m => m.Kind == kind) < (kind == AffixKind.Prefix ? prefixes : suffixes);
        var blocked = CraftAnalysis.Create(item, pool).BlockedFamilies;
        var ilvl = item.ItemLevel;
        List<AffixMod> Candidates(int minLevel) => ModCandidates.Normal(pool, ilvl, blocked, Free, minLevel, null);
        static double Share(List<AffixMod> all, Func<AffixMod, bool> which)
        {
            var total = all.Sum(m => (double)m.Weight!.Value);
            return total > 0 ? all.Where(which).Sum(m => (double)m.Weight!.Value) / total : 0;
        }

        var any = Candidates(0);
        var ladder = any.Where(m => m.LadderKey == mod.LadderKey).ToList();
        if (ladder.Count == 0)
            return null;
        bool Best(AffixMod m) => m.LadderKey == mod.LadderKey && m.Tier == mod.Tier;
        var best = Share(any, Best);
        var (orbTier, orbBest) = (0, best);
        foreach (var (tier, min) in currency is UpgradeCurrency.Transmutation or UpgradeCurrency.Augmentation ? MagicOrbLevels : RareOrbLevels)
            if (mod.Level >= min && Share(Candidates(min), Best) is var chance && chance > orbBest + 1e-9)
                (orbTier, orbBest) = (tier, chance);
        var weight = ladder.Sum(m => (double)m.Weight!.Value);
        var perHit = ladder.Sum(m => m.Weight!.Value * gain(m)) / weight;
        return new SlotOdds(currency, Share(any, m => m.LadderKey == mod.LadderKey), best, orbTier, orbBest, perHit);
    }
}
