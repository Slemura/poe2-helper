using PoeHelper.Domain.Crafting;

namespace PoeHelper.Domain.Levelling;

// A base type of an item class: it drops in areas of at least Level (poe2db lists the required level, which is the
// drop level). Properties are the base's own lines ("Armour: 45", "Physical Damage: 9-12") as poe2db shows them.
public sealed record BaseItem(string Name, int Level, IReadOnlyList<string> Properties);

public sealed record CampaignZone(string Code, int Level, string Name);

// The campaign's area levels, so a base's drop level can be named by the first zone where it starts to drop.
public sealed class CampaignZones
{
    private readonly List<CampaignZone> _byLevel;

    public CampaignZones(IEnumerable<CampaignZone> zones) =>
        _byLevel = zones.OrderBy(z => z.Level).ThenBy(z => z.Code, StringComparer.Ordinal).ToList();

    public IReadOnlyList<CampaignZone> All => _byLevel;

    // The first campaign zone where an item of this drop level can drop; null past the campaign.
    public CampaignZone? FirstAt(int level) => _byLevel.FirstOrDefault(z => z.Level >= level);
}

// The highest area level reached so far, so only a zone above it announces new bases: going back to an older zone
// or a town says nothing, and the zone the program starts in is only remembered (its bases are not new to the player).
public sealed class LevellingProgress
{
    public int? Highest { get; private set; }

    // The level the player came from when this area is a new high, otherwise null.
    public int? Enter(int level, bool initial)
    {
        var previous = Highest;
        if (previous is { } p && level <= p)
            return null;
        Highest = level;
        return initial ? null : previous;
    }
}

// What Ctrl+Alt+C over a levelling item says about its base: Own is the item's base (null when not in the list),
// BetterNow a higher base that already drops at this area level, Next the first base above it.
public sealed record BaseAdvice(BaseItem? Own, BaseItem? BetterNow, BaseItem? Next);

// A mod of the item and its ladder: the best tier this item level can roll (lower number is better) and the first
// better tier that needs a higher item level, null when there is none.
public sealed record TierStep(CraftMod Mod, AffixMod Match, int? BestAtIlvl, AffixMod? Better)
{
    public bool BetterRollsNow => BestAtIlvl is { } best && best < Match.Tier;
}

public static class LevellingBases
{
    // The item's base line: a magic item's single line carries its affixes ("Sharp Broadsword of the Fox"), so the
    // longest base name it contains is taken.
    public static BaseAdvice Advise(IReadOnlyList<BaseItem> bases, string baseLine, int level)
    {
        var own = bases.Where(b => baseLine.Contains(b.Name, StringComparison.Ordinal)).MaxBy(b => b.Name.Length);
        var (current, next) = Around(bases, level);
        var betterNow = own != null && current != null && current.Level > own.Level ? current : null;
        return new BaseAdvice(own, betterNow, next);
    }

    // Normal mods of the item whose better tier needs a higher item level, the nearest unlock first.
    public static IReadOnlyList<TierStep> TierSteps(CraftAnalysis analysis) =>
        analysis.Mods.Where(i => i.Match is { Source: AffixSource.Normal })
            .Select(i =>
            {
                var better = analysis.Pool.Ladder(i.Match!)
                    .Where(m => m.Tier < i.Match!.Tier && m.Level > analysis.Item.ItemLevel)
                    .OrderBy(m => m.Level).FirstOrDefault();
                return new TierStep(i.Mod, i.Match!, i.BestTierAtIlvl, better);
            })
            .Where(s => s.Better != null).OrderBy(s => s.Better!.Level).ToList();

    // The next item level that opens new normal mod tiers of the class, and how many open there: before an alchemy
    // orb on a white base, whether a couple of zones on its mods get better.
    public static (int Level, int Count)? NextTierUnlock(ModPool pool, int itemLevel)
    {
        var above = pool.Normal.Where(m => m.Level > itemLevel).ToList();
        if (above.Count == 0)
            return null;
        var level = above.Min(m => m.Level);
        return (level, above.Count(m => m.Level == level));
    }

    // Bases that start to drop on the way from one area level to the next (previous exclusive, next inclusive):
    // entering a level 22 zone after a level 20 one starts the level 21 and 22 bases.
    public static IReadOnlyList<BaseItem> StartingBetween(IEnumerable<BaseItem> bases, int previousLevel, int level) =>
        bases.Where(b => b.Level > previousLevel && b.Level <= level).OrderBy(b => b.Level).ToList();

    // The best base that drops at this area level (highest drop level), and the next one up.
    public static (BaseItem? Current, BaseItem? Next) Around(IEnumerable<BaseItem> bases, int level)
    {
        var ordered = bases.OrderBy(b => b.Level).ToList();
        return (ordered.LastOrDefault(b => b.Level <= level), ordered.FirstOrDefault(b => b.Level > level));
    }
}
