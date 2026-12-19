namespace PoeHelper.Domain.Crafting;

public static class PlanTargets
{
    // How many targets fit on a rare at once: slots per kind minus fractured junk, one ladder per family group,
    // one lord mod (a single desecration slot), one mod only essences and alloys give. extraJunk: one more fixed junk mod of that kind.
    public static int MaxTargets(CraftAnalysis analysis, CraftTarget target, AffixKind? extraJunk = null)
    {
        var item = analysis.Item;
        var pool = analysis.Pool;
        var ilvl = item.ItemLevel > 0 ? item.ItemLevel : 100;
        var (maxPrefixes, maxSuffixes) = CraftAnalysis.Slots(item with { Rarity = "Rare" });
        var normal = pool.Normal.Select(m => m.LadderKey).ToHashSet();
        var lordOnly = pool.Desecrated.Select(m => m.LadderKey).Where(k => !normal.Contains(k)).ToHashSet();
        var onItem = analysis.Mods.Where(m => m.Match != null).Select(m => m.Match!.LadderKey).ToHashSet();
        var hit = new TargetHit(pool, ilvl, target);
        var ladders = TargetSources(pool)
            .Where(m => m.Level <= ilvl && hit.Matches(m))
            .GroupBy(m => m.LadderKey).Select(g => g.First())
            .OrderByDescending(m => onItem.Contains(m.LadderKey)).ToList();
        var count = 0;
        var crafted = 0;
        foreach (var kind in new[] { AffixKind.Prefix, AffixKind.Suffix })
        {
            var cap = (kind == AffixKind.Prefix ? maxPrefixes : maxSuffixes) -
                      analysis.Mods.Count(m => m.Mod.Kind == kind && m.Mod.Origin == ModOrigin.Fractured &&
                                               (m.Match == null || !target.Ladders.Contains(m.Match.LadderKey))) -
                      (extraJunk == kind ? 1 : 0);
            var families = new HashSet<string>();
            var lords = 0;
            foreach (var m in ladders.Where(m => m.Kind == kind))
            {
                var lord = lordOnly.Contains(m.LadderKey);
                if (cap <= 0)
                    break;
                if (m.SharesFamily(families) || (lord && lords > 0) || (m.CraftedOnly && crafted >= item.MaxCrafted))
                    continue;
                families.UnionWith(m.Families);
                lords += lord ? 1 : 0;
                crafted += m.CraftedOnly ? 1 : 0;
                count++;
                cap--;
            }
        }
        return count;
    }

    // Not yet collected targets available at ilvl, merged by shared families (only one of them fits on an item).
    public static List<TargetGroup> Groups(CraftAnalysis analysis, CraftTarget target)
    {
        var ilvl = analysis.Item.ItemLevel > 0 ? analysis.Item.ItemLevel : 100;
        var reached = NextStep.ReachedLadders(analysis, target);
        var hit = new TargetHit(analysis.Pool, ilvl, target);
        var ladders = TargetSources(analysis.Pool)
            .Where(m => m.Level <= ilvl && hit.Matches(m))
            .GroupBy(m => m.LadderKey).Select(g => g.OrderBy(m => m.Tier).First()).ToList();
        var groups = new List<(HashSet<string> Ladders, HashSet<string> Families, List<AffixMod> Mods)>();
        foreach (var m in ladders)
        {
            var joined = groups.Where(g => m.SharesFamily(g.Families)).ToList();
            var merged = (Ladders: new HashSet<string> { m.LadderKey }, Families: m.Families.ToHashSet(), Mods: new List<AffixMod> { m });
            foreach (var g in joined)
            {
                merged.Ladders.UnionWith(g.Ladders);
                merged.Families.UnionWith(g.Families);
                merged.Mods.AddRange(g.Mods);
                groups.Remove(g);
            }
            groups.Add(merged);
        }
        return groups.Where(g => !g.Ladders.Overlaps(reached))
            .Select(g => new TargetGroup(g.Ladders, string.Join(" / ", g.Mods.Select(m => ModPages.Template(m.Text)).Distinct()))).ToList();
    }

    internal static IEnumerable<AffixMod> TargetSources(ModPool pool) =>
        pool.Normal.Concat(pool.Desecrated).Concat(pool.Essence);
}
