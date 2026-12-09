namespace PoeHelper.Domain.Crafting;

// Slot discipline: no junk in a slot that a later target needs, unless it can still be freed without risking a collected target.
internal sealed partial class PlanSearch
{
    private static readonly AffixKind[] Kinds = [AffixKind.Prefix, AffixKind.Suffix];

    // The cheapest action whose run keeps discipline (Broken empty); when none does, the cheapest one that ran and the kinds
    // whose slots it blocked.
    private (PlanChoice Choice, StageRun Run, List<AffixKind> Broken)? Disciplined(CraftAnalysis current, PlanChoice planned,
        IReadOnlyList<PlanChoice> others, CraftTarget stageTarget, TargetGroup g, string? spare)
    {
        (PlanChoice, StageRun, List<AffixKind>)? fallback = null;
        foreach (var choice in others.Prepend(planned))
        {
            if (TypicalRun(current, choice, stageTarget, g) is not { } run)
                continue;
            if (g.Ladders.Count == 0)
                return (choice, run, []);
            var after = CraftAnalysis.Create(run.Item, Pool);
            var broken = Kinds.Where(k => ClearSlot.Blocked(after, _target, _groups, k, spare) > ClearSlot.Blocked(current, _target, _groups, k, spare))
                .ToList();
            if (broken.Count == 0)
                return (choice, run, []);
            fallback ??= (choice, run, broken);
        }
        return fallback;
    }

    // Freeing the junk slots of a kind while no collected target of that kind can be stripped (one Annulment a slot).
    private (PlanChoice Choice, CraftTarget Target, TargetGroup Goal)? SafeClear(CraftAnalysis current, IEnumerable<AffixKind> kinds)
    {
        if (_stages.Count > 0 && _stages[^1].Choice.Policy == StagePolicy.ClearSlot)
            return null;
        var collected = NextStep.ReachedLadders(current, _target);
        var kept = _target with { Ladders = collected.ToHashSet(), Whole = _target.Ladders };
        var open = _groups.Where(g => !g.Ladders.Overlaps(collected)).ToList();
        foreach (var kind in kinds)
            if (ClearSlot.Need(current, _target, open, kind) is > 0 and var need &&
                ClearSlot.Choice(current, kept, kind, _price, need) is { Risk: <= 1e-9, Cost: not null } clear)
                return (clear, kept, new TargetGroup([], ClearSlot.Goal(kind)));
        return null;
    }
}
