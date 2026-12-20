namespace PoeHelper.Domain.Crafting;

// FreeSlot: an orb adds it. BetterTier: the item has the mod in a lower tier. SameFamily: a mod of the item blocks it.
// Replace: its side is full, so it costs the mod that adds the least. Essence: a magic item turns rare with it.
// PerfectEssence: replaces a random mod of a rare item.
public enum UpgradeWay { FreeSlot, BetterTier, SameFamily, Replace, Essence, PerfectEssence }

// Annul removes one of Removable mods (one of RemovableOfKind with Sinistral or Dextral Annulment); Wanted of them do.
public sealed record Removal(int Wanted, int Removable, int RemovableOfKind);

// Where a candidate mod goes on the item and which mods it costs. Fractured mods stay; targets are never given up.
// dpsOf: the chosen view; totalOf: the whole damage, which breaks ties (physical mods are all worthless to elemental damage,
// yet losing flat physical costs less than losing increased physical).
internal sealed class UpgradePlacement(
    CraftAnalysis analysis, Func<IEnumerable<CraftMod>, double> dpsOf, Func<IEnumerable<CraftMod>, double> totalOf, IReadOnlySet<string> targets)
{
    private const double TieDps = 0.5;

    private CraftItem Item => analysis.Item;

    public (UpgradeWay Way, IReadOnlyList<CraftMod> Replaces)? Place(AffixMod mod)
    {
        if (mod.Source == AffixSource.Essence)
            return Item.CraftedFull ? null : mod.PerfectEssence ? PerfectEssence(mod) : Essence(mod);
        if (analysis.Mods.FirstOrDefault(i => i.Match?.LadderKey == mod.LadderKey) is { } same)
        {
            var better = same.Match!.Source != mod.Source || mod.Tier < same.Match.Tier;
            return same.Mod.Origin == ModOrigin.Fractured || !better ? null : (UpgradeWay.BetterTier, [same.Mod]);
        }
        if (analysis.Mods.FirstOrDefault(i => i.Match != null && mod.SharesFamily(i.Match.Families)) is { } blocker)
            return Kept(blocker) ? null : (UpgradeWay.SameFamily, [blocker.Mod]);
        if (UpgradeOdds.HasSlot(Item, mod.Kind))
            return (UpgradeWay.FreeSlot, []);
        var weakest = Weakest(mod.Kind);
        return weakest.Count == 0 ? null : (UpgradeWay.Replace, weakest);
    }

    public Removal RemovalOf(IReadOnlyList<CraftMod> replaces, AffixKind kind)
    {
        var removable = Item.Mods.Where(m => m.Origin != ModOrigin.Fractured).ToList();
        return new Removal(replaces.Count, removable.Count, removable.Count(m => m.Kind == kind));
    }

    // Every mod of the side whose loss is the smallest (several suffixes adding no damage are all fine to lose).
    private List<CraftMod> Weakest(AffixKind kind)
    {
        var mine = Item.Mods.Where(m => m.Kind == kind && !Kept(m)).ToList();
        if (mine.Count == 0)
            return [];
        var left = mine.Select(m => (Mod: m, Dps: dpsOf(Without(m)), Total: totalOf(Without(m)))).ToList();
        var best = left.Max(x => x.Dps);
        var ties = left.Where(x => x.Dps >= best - TieDps).ToList();
        var bestTotal = ties.Max(x => x.Total);
        return ties.Where(x => x.Total >= bestTotal - TieDps).Select(x => x.Mod).ToList();
    }

    private IEnumerable<CraftMod> Without(CraftMod mod) => Item.Mods.Where(x => !ReferenceEquals(x, mod));

    private (UpgradeWay, IReadOnlyList<CraftMod>)? Essence(AffixMod essence)
    {
        if (Item.Rarity != "Magic" || analysis.BlockedFamilies.Overlaps(essence.Families))
            return null;
        return (UpgradeWay.Essence, []);
    }

    // The essence removes a random mod among those whose removal lets it fit; each is as likely.
    private (UpgradeWay, IReadOnlyList<CraftMod>)? PerfectEssence(AffixMod essence)
    {
        if (Item.Rarity != "Rare")
            return null;
        var valid = Item.Mods.Where(m => m.Origin != ModOrigin.Fractured).Where(m =>
        {
            var rest = Item with { Mods = Item.Mods.Where(x => !ReferenceEquals(x, m)).ToList() };
            return UpgradeOdds.HasSlot(rest, essence.Kind) && !CraftAnalysis.Create(rest, analysis.Pool).BlockedFamilies.Overlaps(essence.Families);
        }).ToList();
        return valid.Count == 0 ? null : (UpgradeWay.PerfectEssence, valid);
    }

    private bool Kept(ModInfo info) => info.Mod.Origin == ModOrigin.Fractured || targets.Contains(info.Match!.LadderKey);

    private bool Kept(CraftMod mod) =>
        mod.Origin == ModOrigin.Fractured || analysis.Mods.FirstOrDefault(i => ReferenceEquals(i.Mod, mod))?.Match is { } m && targets.Contains(m.LadderKey);
}
