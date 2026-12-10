namespace PoeHelper.Domain.Crafting;

// Following a built plan on the item as it is now, instead of planning again after every action: which stage the item is
// at, and one run of that stage by its own instruction (it stops on the stage's goal, not on any target).
public static class PlanFollow
{
    // The first stage not done yet on this item; Stages.Count when every stage is done.
    public static int Current(GoalPlanResult plan, CraftAnalysis current, CraftTarget target, Func<string, double?> price)
    {
        var reached = NextStep.ReachedLadders(current, target);
        for (var i = 0; i < plan.Stages.Count; i++)
            if (!Done(plan, i, current, target, reached, price))
                return i;
        return plan.Stages.Count;
    }

    private static bool Done(GoalPlanResult plan, int i, CraftAnalysis current, CraftTarget target, IReadOnlySet<string> reached,
        Func<string, double?> price)
    {
        var stage = plan.Stages[i];
        if (stage.GoalLadders.Count > 0)
            return reached.Overlaps(stage.GoalLadders);
        return stage.Choice.Policy switch
        {
            StagePolicy.Once => current.Item.Rarity == "Rare",
            // A fracture that fixed junk is not done: that base cannot go on (the plan starts over on a new one).
            StagePolicy.Fracture => current.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured && m.Match != null &&
                                                         (target.Fracture ?? m.Match.LadderKey) == m.Match.LadderKey && reached.Contains(m.Match.LadderKey)),
            StagePolicy.Divine => PlanChoices.Divine(current, target, price) == null,
            // A slot was freed when the stage after it is done or the kind has room now.
            StagePolicy.ClearSlot => (i + 1 < plan.Stages.Count && Done(plan, i + 1, current, target, reached, price)) ||
                                     ClearSlot.Choice(current, Kept(current, target), stage.Choice.FillKind ?? AffixKind.Prefix, price, stage.Choice.FillTo) == null,
            _ => false,
        };
    }

    private static CraftTarget Kept(CraftAnalysis current, CraftTarget target) =>
        target with { Ladders = NextStep.ReachedLadders(current, target).ToHashSet(), Whole = target.Ladders };

    // The action the stage takes on this item: the planned one, picked again for this item (a fill depends on the mods now);
    // the cheapest one for the stage goal when it no longer applies; freeing a slot first when the goal's kind is full.
    // Null when the stage cannot go on here (a fracture fixed junk: a new base).
    public static (PlanChoice Choice, CraftTarget Target)? Action(PlanStage stage, CraftAnalysis current, CraftTarget target,
        Func<string, double?> price)
    {
        var kept = Kept(current, target);
        switch (stage.Choice.Policy)
        {
            case StagePolicy.Fracture:
                return current.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured) ? null : (stage.Choice, target);
            case StagePolicy.Divine:
                return (stage.Choice, target);
            case StagePolicy.Once:
                return current.Item.Rarity == "Magic" ? (stage.Choice, kept) : null;
            case StagePolicy.ClearSlot:
                return ClearSlot.Choice(current, kept, stage.Choice.FillKind ?? AffixKind.Prefix, price, stage.Choice.FillTo) is { } clear ? (clear, kept) : null;
        }
        var stageTarget = kept with { Ladders = kept.Ladders.Concat(stage.GoalLadders).ToHashSet() };
        var all = PlanChoices.All(current, stageTarget, price, current.Item.Rarity == "Normal", PlanChoices.Recovery(current, target, price), target)
            .Where(c => c.Cost != null).ToList();
        if (PlanChoices.Like(stage.Choice, all) is { } same)
            return (same, stageTarget);
        if (all.MinBy(c => c.Cost!.Value) is { } cheapest)
            return (cheapest, stageTarget);
        return ClearSlot.KindOf(current, new TargetGroup([.. stage.GoalLadders], stage.Goal)) is { } kind &&
               ClearSlot.Choice(current, kept, kind, price) is { } free
            ? (free, kept)
            : null;
    }

    // The fracture fixed a mod that is not its target: this base cannot go on, the plan takes a new one.
    public static bool NeedsNewBase(PlanStage stage, CraftAnalysis current) =>
        stage.Choice.Policy == StagePolicy.Fracture && current.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured);

    // A new base after a missed fracture: the stages before it again, then one more fracture; each run in order.
    // Stops early when a stage gets nowhere or the fracture misses again (the next call starts over once more).
    public static List<(int Stage, StageRun Run)> Replay(GoalPlanResult plan, int fracture, CraftAnalysis white, CraftTarget target,
        Func<string, double?> price, Random rng, CancellationToken ct = default)
    {
        var runs = new List<(int, StageRun)>();
        var item = white;
        for (var guard = 0; guard <= fracture + 2; guard++)
        {
            ct.ThrowIfCancellationRequested();
            var at = Current(plan, item, target, price);
            if (at > fracture || Run(plan.Stages[at], item, target, price, rng, ct) is not { } run)
                break;
            runs.Add((at, run));
            item = CraftAnalysis.Create(run.Item, item.Pool);
            if (at == fracture)
                break;
        }
        return runs;
    }

    // One run of the stage on this item; null when it gets nowhere.
    public static StageRun? Run(PlanStage stage, CraftAnalysis current, CraftTarget target, Func<string, double?> price, Random rng,
        CancellationToken ct = default) =>
        Action(stage, current, target, price) is var (choice, stageTarget)
            ? StageRunner.Run(current, choice, stageTarget, rng, price, ct: ct)
            : null;
}
