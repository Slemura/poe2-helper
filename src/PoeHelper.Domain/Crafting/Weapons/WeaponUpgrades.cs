namespace PoeHelper.Domain.Crafting;

// Gains are in damage per second of the chosen view at the middle and the top of the mod's range; TotalGain is the
// change of the whole damage (it differs when only physical or elemental damage is counted). Essence: an essence that
// gives the same mod as the orb does, on a magic item.
public sealed record UpgradeOption(
    AffixMod Mod, UpgradeWay Way, double AverageGain, double MaxGain, double TotalGain, IReadOnlyList<CraftMod> Replaces,
    Removal? Removal, SlotOdds? Odds, AffixMod? Essence = null);

public sealed record UpgradeReport(
    double Current, double DivineMax, bool Corrupted, QualityAdvice? Quality, IReadOnlyList<RuneAdvice> Runes,
    WeaponCeiling? Ceiling, IReadOnlyList<UpgradeOption> Options);

// Which affix raises an attack weapon's damage per second the most, given what the item already has.
public static class WeaponUpgrades
{
    private const double MinGain = 0.5;

    public static UpgradeReport? Evaluate(CraftAnalysis analysis, DpsView view, IReadOnlySet<string>? targets = null)
    {
        if (analysis.Item.Weapon is not { } weapon)
            return null;
        var dps = new WeaponDps(weapon);
        var item = analysis.Item;
        var effect = WeaponDps.Effect(item.Mods, RollPick.Current);
        var current = dps.Of(effect, view);
        if (item.Corrupted)
            return new UpgradeReport(current, current, true, null, [], null, []);
        var divine = dps.Of(WeaponDps.Effect(item.Mods.Where(m => m.Origin != ModOrigin.Fractured), RollPick.Max)
            .Plus(WeaponDps.Effect(item.Mods.Where(m => m.Origin == ModOrigin.Fractured), RollPick.Current)), view);
        var placement = new UpgradePlacement(analysis, mods => dps.Of(WeaponDps.Effect(mods, RollPick.Current), view),
            mods => dps.Of(WeaponDps.Effect(mods, RollPick.Current), view with { Metric = DpsMetric.Total }), targets ?? new HashSet<string>());
        var options = Candidates(analysis)
            .Select(mod => Option(analysis, dps, view, current, placement, mod))
            .OfType<UpgradeOption>()
            .Where(o => o.AverageGain >= MinGain)
            .ToList();
        return new UpgradeReport(current, Math.Max(current, divine), false,
            WeaponExtras.Quality(item, dps, effect, view, current), WeaponExtras.Runes(analysis.Pool, weapon, dps, effect, view, current),
            WeaponExtras.Ceiling(analysis, dps, view),
            Merged(options).OrderByDescending(o => o.AverageGain).ThenByDescending(o => o.MaxGain).ToList());
    }

    // The best tier the item level allows, per ladder and source; an essence gives the strongest grade it can.
    // Desecration needs a rare item.
    private static IEnumerable<AffixMod> Candidates(CraftAnalysis analysis)
    {
        var ilvl = analysis.Item.ItemLevel;
        var pool = analysis.Pool;
        var desecrated = analysis.Item.Rarity == "Rare" ? pool.Desecrated : [];
        return pool.Normal.Where(m => m.Weight != null).Concat(desecrated).Concat(pool.Essence)
            .Where(m => m.Level <= ilvl && !WeaponEffect.Of(m, RollPick.Max).IsEmpty)
            .GroupBy(m => (m.Source, m.LadderKey, m.PerfectEssence, m.Text))
            .GroupBy(g => (g.Key.Source, g.Key.LadderKey, g.Key.PerfectEssence))
            .Select(g => g.Key.Source == AffixSource.Essence ? g.SelectMany(x => x).MaxBy(m => m.Level)! : g.SelectMany(x => x).MinBy(m => m.Tier)!);
    }

    private static UpgradeOption? Option(CraftAnalysis analysis, WeaponDps dps, DpsView view, double current, UpgradePlacement placement, AffixMod mod)
    {
        if (placement.Place(mod) is not { } place)
            return null;
        var (way, replaces) = place;
        var item = analysis.Item;
        var total = view with { Metric = DpsMetric.Total };
        var totalNow = dps.Of(WeaponDps.Effect(item.Mods, RollPick.Current), total);
        // A perfect essence takes a random mod: its gain is the average over the mods it may take.
        var losses = way == UpgradeWay.PerfectEssence ? replaces.Select(r => (IReadOnlyList<CraftMod>)[r]).ToList() : [replaces.Take(1).ToList()];
        double Gain(AffixMod added, RollPick pick, DpsView v, double now) => losses.Average(lost =>
            dps.Of(WeaponDps.Effect(item.Mods.Where(m => !lost.Contains(m)), RollPick.Current).Plus(WeaponEffect.Of(added, pick)), v) - now);
        SlotOdds? odds = null;
        Removal? removal = null;
        if (mod.Source == AffixSource.Normal)
        {
            var rest = replaces.Count > 0 && way != UpgradeWay.PerfectEssence ? item with { Mods = item.Mods.Where(m => !ReferenceEquals(m, replaces[0])).ToList() } : item;
            odds = UpgradeOdds.For(rest, analysis.Pool, mod, m => Gain(m, RollPick.Average, view, current));
        }
        if (way is UpgradeWay.BetterTier or UpgradeWay.SameFamily or UpgradeWay.Replace)
            removal = placement.RemovalOf(replaces, mod.Kind);
        return new UpgradeOption(mod, way, Gain(mod, RollPick.Average, view, current), Gain(mod, RollPick.Max, view, current),
            Gain(mod, RollPick.Average, total, totalNow), replaces, removal, odds);
    }

    // A magic item's essence that gives the same mod as an orb would: one row with both ways.
    private static IEnumerable<UpgradeOption> Merged(List<UpgradeOption> options)
    {
        var essences = options.Where(o => o.Way == UpgradeWay.Essence).ToList();
        var used = new HashSet<UpgradeOption>();
        foreach (var option in options.Where(o => o.Way != UpgradeWay.Essence))
        {
            var twin = essences.FirstOrDefault(e => !used.Contains(e) && e.Mod.Kind == option.Mod.Kind && e.Mod.Text == option.Mod.Text);
            if (twin != null && option.Way == UpgradeWay.FreeSlot)
            {
                used.Add(twin);
                yield return option with { Essence = twin.Mod };
            }
            else
                yield return option;
        }
        foreach (var essence in essences.Where(e => !used.Contains(e)))
            yield return essence;
    }
}
