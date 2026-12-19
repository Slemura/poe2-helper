namespace PoeHelper.Domain.Crafting;

// A rare bought with some of the targets on it and open slots for the rest.
public sealed record FinishBase(IReadOnlyList<TargetGroup> Bought, IReadOnlyList<TargetGroup> Missing, CraftItem Item,
    int FreePrefixes, int FreeSuffixes);

// "Where to start the finishing craft": players rarely take five targets from a white base, they buy an item with most of
// them and finish it. The bases are one and two targets short of the goal; each is priced by the usual plan from it.
public static class FinishPlan
{
    private const int MaxBases = 16;
    private const int RollTries = 40;

    public static List<FinishBase> Bases(CraftAnalysis analysis, CraftTarget target, int goal)
    {
        var pool = analysis.Pool;
        var empty = analysis.Item with { Rarity = "Rare", Name = "", Corrupted = false, Mods = [] };
        var groups = PlanTargets.Groups(CraftAnalysis.Create(empty, pool), target);
        var result = new List<FinishBase>();
        for (var size = Math.Min(goal - 1, groups.Count - 1); size >= Math.Max(1, goal - 2) && result.Count < MaxBases; size--)
        {
            foreach (var bought in Subsets(groups, size))
            {
                if (result.Count >= MaxBases)
                    break;
                if (Item(empty, pool, target, bought) is not { } item)
                    continue;
                var (maxPrefixes, maxSuffixes) = CraftAnalysis.Slots(item);
                result.Add(new FinishBase(bought, groups.Except(bought).ToList(), item,
                    maxPrefixes - item.Mods.Count(m => m.Kind == AffixKind.Prefix),
                    maxSuffixes - item.Mods.Count(m => m.Kind == AffixKind.Suffix)));
            }
        }
        return result;
    }

    // The searched plan takes only safe actions, so on a bought item it avoids Annulment and pays for slow safe ways;
    // the player's scheme risks a bought target and collects it again. The cheaper of the two that reaches the goal.
    public static (GoalPlanResult Plan, bool Scheme) Plan(FinishBase start, ModPool pool, CraftTarget target, int goal,
        Func<string, double?> price, CancellationToken ct = default)
    {
        var analysis = CraftAnalysis.Create(start.Item, pool);
        var plan = GoalPlan.Build(analysis, target, goal, price, ct: ct);
        GoalPlanResult? scheme = null;
        try
        {
            scheme = SchemePlan.Finish(analysis, target, goal, price, ct: ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The scheme is a second opinion: when it fails, the plan stands alone.
        }
        return scheme is { Stopped: null } && (plan.Stopped != null || scheme.Total < plan.Total) ? (scheme, true) : (plan, false);
    }

    private static IEnumerable<List<TargetGroup>> Subsets(List<TargetGroup> groups, int size, int from = 0)
    {
        if (size == 0)
        {
            yield return [];
            yield break;
        }
        for (var i = from; i <= groups.Count - size; i++)
            foreach (var rest in Subsets(groups, size - 1, i + 1))
                yield return [groups[i], .. rest];
    }

    // One mod per bought target: the lowest tier that still counts (it is the cheapest to buy), on a side with room.
    // Null when they do not fit on one item or a value threshold is never met.
    private static CraftItem? Item(CraftItem empty, ModPool pool, CraftTarget target, List<TargetGroup> bought)
    {
        var ilvl = empty.ItemLevel > 0 ? empty.ItemLevel : 100;
        var hit = new TargetHit(pool, ilvl, target);
        var (maxPrefixes, maxSuffixes) = CraftAnalysis.Slots(empty);
        var picked = new List<AffixMod>();
        foreach (var group in bought)
        {
            var mod = PlanTargets.TargetSources(pool)
                .Where(m => m.Level <= ilvl && group.Ladders.Contains(m.LadderKey) && hit.Matches(m))
                .Where(m => picked.Count(p => p.Kind == m.Kind) < (m.Kind == AffixKind.Prefix ? maxPrefixes : maxSuffixes))
                .Where(m => m.Source != AffixSource.Desecrated || picked.All(p => p.Source != AffixSource.Desecrated))
                .Where(m => m.Source != AffixSource.Essence || picked.Count(p => p.Source == AffixSource.Essence) < empty.MaxCrafted)
                .OrderBy(m => m.Source).ThenByDescending(m => m.Tier).FirstOrDefault();
            if (mod == null)
                return null;
            picked.Add(mod);
        }
        var ladders = bought.SelectMany(g => g.Ladders).ToHashSet();
        var rng = new Random(11);
        for (var i = 0; i < RollTries; i++)
        {
            var item = empty with { Mods = picked.Select(m => CraftSim.Rolled(m, Origin(m), rng)).ToList() };
            if (NextStep.ReachedLadders(CraftAnalysis.Create(item, pool), target).Count(ladders.Contains) == bought.Count)
                return item;
        }
        return null;
    }

    private static ModOrigin Origin(AffixMod m) => m.Source switch
    {
        AffixSource.Desecrated => ModOrigin.Desecrated,
        AffixSource.Essence => ModOrigin.Essence,
        _ => ModOrigin.Normal,
    };
}
