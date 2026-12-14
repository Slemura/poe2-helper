namespace PoeHelper.Domain.Crafting;

// FreeSlot: an open prefix or suffix takes it. BetterTier: the item has the mod in a lower tier. SameFamily: a mod of the
// item blocks it. Replace: the slots of its kind are full, so it costs the mod that adds the least.
public enum UpgradeWay { FreeSlot, BetterTier, SameFamily, Replace }

// Gains are in damage per second of the chosen metric, at the middle and at the top of the mod's range.
public sealed record UpgradeOption(AffixMod Mod, UpgradeWay Way, double AverageGain, double MaxGain, CraftMod? Replaces, double? ExaltChance);

public sealed record UpgradeReport(double Current, double DivineMax, IReadOnlyList<UpgradeOption> Options);

// Which affix raises an attack weapon's damage per second the most, given what the item already has.
public static class WeaponUpgrades
{
    private const double MinGain = 0.5;

    public static UpgradeReport? Evaluate(CraftAnalysis analysis, DpsMetric metric)
    {
        if (analysis.Item.Weapon is not { } weapon)
            return null;
        var dps = new WeaponDps(weapon);
        var mods = analysis.Item.Mods;
        var current = dps.Of(WeaponDps.Effect(mods, RollPick.Current), metric);
        var divine = dps.Of(WeaponDps.Effect(mods.Where(m => m.Origin != ModOrigin.Fractured), RollPick.Max)
            .Plus(WeaponDps.Effect(mods.Where(m => m.Origin == ModOrigin.Fractured), RollPick.Current)), metric);
        var options = Candidates(analysis)
            .Select(c => Option(analysis, dps, metric, current, c))
            .OfType<UpgradeOption>()
            .Where(o => o.AverageGain >= MinGain)
            .OrderByDescending(o => o.AverageGain).ThenByDescending(o => o.MaxGain)
            .ToList();
        return new UpgradeReport(current, Math.Max(current, divine), options);
    }

    // The best tier the item level allows, per ladder and source; an essence gives the strongest grade it can.
    private static IEnumerable<AffixMod> Candidates(CraftAnalysis analysis)
    {
        var ilvl = analysis.Item.ItemLevel;
        var pool = analysis.Pool;
        return pool.Normal.Where(m => m.Weight != null).Concat(pool.Desecrated).Concat(pool.Essence)
            .Where(m => m.Level <= ilvl && !WeaponEffect.Of(m, RollPick.Max).IsEmpty)
            .GroupBy(m => (m.Source, m.LadderKey, m.PerfectEssence))
            .Select(g => g.Key.Source == AffixSource.Essence ? g.MaxBy(m => m.Level)! : g.MinBy(m => m.Tier)!);
    }

    private static UpgradeOption? Option(CraftAnalysis analysis, WeaponDps dps, DpsMetric metric, double current, AffixMod mod)
    {
        var (way, replaced) = Place(analysis, dps, metric, mod);
        if (replaced is { Origin: ModOrigin.Fractured } || way == null)
            return null;
        var kept = analysis.Item.Mods.Where(m => !ReferenceEquals(m, replaced)).ToList();
        var keptEffect = WeaponDps.Effect(kept, RollPick.Current);
        double Gain(RollPick pick) => dps.Of(keptEffect.Plus(WeaponEffect.Of(mod, pick)), metric) - current;
        var chance = way == UpgradeWay.FreeSlot && mod.Source == AffixSource.Normal ? ExaltChance(analysis, mod) : null;
        return new UpgradeOption(mod, way.Value, Gain(RollPick.Average), Gain(RollPick.Max), replaced, chance);
    }

    private static (UpgradeWay? Way, CraftMod? Replaced) Place(CraftAnalysis analysis, WeaponDps dps, DpsMetric metric, AffixMod mod)
    {
        if (analysis.Mods.FirstOrDefault(i => i.Match?.LadderKey == mod.LadderKey) is { } same)
            return (same.Match!.Source == mod.Source && same.Match.Tier <= mod.Tier ? null : UpgradeWay.BetterTier, same.Mod);
        if (analysis.Mods.FirstOrDefault(i => i.Match != null && mod.SharesFamily(i.Match.Families)) is { } blocker)
            return (UpgradeWay.SameFamily, blocker.Mod);
        var (prefixes, suffixes) = Slots(analysis);
        var taken = analysis.Item.Mods.Count(m => m.Kind == mod.Kind);
        if (taken < (mod.Kind == AffixKind.Prefix ? prefixes : suffixes))
            return (UpgradeWay.FreeSlot, null);
        var weakest = analysis.Item.Mods
            .Where(m => m.Kind == mod.Kind && m.Origin != ModOrigin.Fractured)
            .MaxBy(m => dps.Of(WeaponDps.Effect(analysis.Item.Mods.Where(x => !ReferenceEquals(x, m)), RollPick.Current), metric));
        return weakest == null ? (null, null) : (UpgradeWay.Replace, weakest);
    }

    // A white or magic base is counted as rare: regal and exalted orbs fill it up to three of each.
    private static (int Prefixes, int Suffixes) Slots(CraftAnalysis analysis) =>
        CraftAnalysis.Slots(analysis.Item with { Rarity = "Rare" });

    private static double? ExaltChance(CraftAnalysis analysis, AffixMod mod)
    {
        var (prefixes, suffixes) = Slots(analysis);
        bool Free(AffixKind kind) => analysis.Item.Mods.Count(m => m.Kind == kind) < (kind == AffixKind.Prefix ? prefixes : suffixes);
        var candidates = ModCandidates.Normal(analysis.Pool, analysis.Item.ItemLevel, analysis.BlockedFamilies, Free, 0, null);
        var total = candidates.Sum(m => (double)m.Weight!.Value);
        return total > 0 ? candidates.Where(m => m.LadderKey == mod.LadderKey).Sum(m => (double)m.Weight!.Value) / total : null;
    }
}
