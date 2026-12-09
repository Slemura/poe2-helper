namespace PoeHelper.Domain.Crafting;

public static class PlanChoices
{
    // whiteBase: a missed single attempt (Transmutation, Alchemy) can start over on a new white base.
    // magic: the item is magic, see the miss loop choice below.
    // byKind: only the miss loop that annuls by kind (Sinistral/Dextral Annulment), even when a plain one is cheaper.
    public static PlanChoice? Choice(StepResult r, Func<string, double?> price, bool whiteBase = true, bool magic = false, bool byKind = false)
    {
        if (byKind && r.Loops?.Any(l => l.How == NextStep.KindLoop) != true)
            return null;
        var looped = r.Loops is { Count: > 0 };
        // Good is 1 - miss for several mods at once: a target no attempt can roll leaves a float residue (~1e-16), not 0.
        if ((r.Unavailable != null && !(r.Unavailable == NextStep.NoSlots && looped)) || (r.Good <= 1e-9 && !looped) || r.Spec == null ||
            r.Risk > 1e-9 || (r.GoodLabel != StepGoal.Target && r.Plan == null))
            return null;
        // Whittling is safe only now: after new mods the lowest one may be a target.
        if (r.Repeatable && r.Spec.Remove == RemoveRule.Lowest)
            return null;
        if (r.Plan is { } plan)
            return r.Warning != null ? null : new PlanChoice(r, StagePolicy.Strategy, plan, Sum(plan, price));
        if (r.Loops is { } loops)
        {
            if (loops.Count == 0)
                return null;
            // On a magic item a plain Annulment picks one of two mods and strips the collected target half the time; the run
            // then has to roll it again, which the loop estimate does not price (Augmentation loops 400x the estimate).
            // There a loop that cannot strip it wins. On a rare item the estimate holds (GoalPlanTests, Monte Carlo).
            var safe = byKind ? loops.Where(l => l.How == NextStep.KindLoop).ToList() : magic ? loops.Where(l => l.Risk <= 1e-9).ToList() : [];
            var best = (safe.Count > 0 ? safe : loops).Select(l => (Loop: l, Cost: Sum(l.Expected, price)))
                .OrderBy(x => x.Cost ?? double.MaxValue).First();
            var policy = best.Loop.How.Contains("Omen of Light", StringComparison.Ordinal) ? StagePolicy.LightLoop
                : best.Loop.How == NextStep.KindLoop ? StagePolicy.AnnulKindLoop : StagePolicy.AnnulLoop;
            return new PlanChoice(r, policy, best.Loop.Expected, best.Cost);
        }
        if (!r.Repeatable && !whiteBase && r.Good < 1 - 1e-9)
            return null;
        List<(string, double)> expected = r.Currencies.Select(c => (c, 1 / r.Good)).ToList();
        return new PlanChoice(r, r.Repeatable ? StagePolicy.Repeat : StagePolicy.Fresh, expected, Sum(expected, price));
    }

    // The planned action among the ones for this item: the same one; for a fill-then-essence the same essence and omen filled
    // to the same mod count (how many fills that takes depends on the junk already there). Null when none is like it.
    public static PlanChoice? Like(PlanChoice planned, IReadOnlyList<PlanChoice> all) =>
        all.FirstOrDefault(c => c.Policy == planned.Policy && c.Step.Label.Equals(planned.Step.Label)) ??
        (planned.Policy == StagePolicy.RiskyOnce
            ? all.Where(c => c.Policy == StagePolicy.RiskyOnce && c.FillKind == planned.FillKind && c.Step.Currencies.SequenceEqual(planned.Step.Currencies))
                .MinBy(c => Math.Abs(c.FillTo - planned.FillTo))
            : null);

    public static double? Sum(IEnumerable<(string Currency, double Count)> items, Func<string, double?> price)
    {
        double sum = 0;
        foreach (var (currency, count) in items)
        {
            if (price(currency) is not { } p)
                return null;
            sum += p * count;
        }
        return sum;
    }

    public static double? Sum(Dictionary<string, double> used, Func<string, double?> price) =>
        Sum(used.Select(x => (x.Key, x.Value)), price);

    public static PlanChoice? Divine(CraftAnalysis current, CraftTarget target, Func<string, double?> price, bool evenIfMet = false)
    {
        if (DivineOdds.Odds(current, target) is not { Chance: > 0 } odds || (odds.Met && !evenIfMet) || price("Divine Orb") is not { } divine)
            return null;
        var step = new StepResult("Divine Orb", ["Divine Orb"], odds.Chance, 0, StepGoal.TargetValues, null, [], true,
            Spec: new StepSpec(StepAction.Divine));
        return new PlanChoice(step, StagePolicy.Divine, [("Divine Orb", 1 / odds.Chance)], divine / odds.Chance);
    }

    // risky: also consider Chaos that may strip a collected target (paying for its recovery); false for the recovery itself.
    public static PlanChoice? ForStage(CraftAnalysis current, CraftTarget target, IReadOnlySet<string> goalLadders, Func<string, double?> price,
        out CraftTarget stageTarget, bool risky = true)
    {
        stageTarget = target with { Ladders = NextStep.ReachedLadders(current, target).Concat(goalLadders).ToHashSet(), Whole = target.Whole ?? target.Ladders };
        return All(current, stageTarget, price, current.Item.Rarity == "Normal", risky ? Recovery(current, target, price) : null, target)
            .Where(c => c.Cost != null).MinBy(c => c.Cost!.Value);
    }

    // full: the whole plan target. A stage sees only its own targets, so without it a bone may take the only desecration
    // slot that a later lord-mod target needs.
    public static List<PlanChoice> All(CraftAnalysis current, CraftTarget stageTarget, Func<string, double?> price, bool white,
        PlanChoice? recovery, CraftTarget? full = null)
    {
        var results = NextStep.Evaluate(current, stageTarget);
        var magic = current.Item.Rarity == "Magic";
        var choices = results.Select(r => Choice(r, price, white, magic)).OfType<PlanChoice>().ToList();
        // The miss annulled by kind is offered beside a cheaper plain Annulment: it cannot strip a target of the other kind.
        choices.AddRange(results.Select(r => Choice(r, price, white, magic, byKind: true)).OfType<PlanChoice>()
            .Where(k => !choices.Any(c => c.Step == k.Step && c.Policy == k.Policy)).ToList());
        if (recovery != null)
        {
            choices.AddRange(RiskyChaos.Choices(current, stageTarget, results, price, recovery));
            choices.AddRange(RiskyEssence.Choices(current, stageTarget, full ?? stageTarget, results, price));
        }
        if (full != null && LordSlotReserved(current, full, stageTarget))
            choices.RemoveAll(c => c.Step.Spec?.Action == StepAction.Desecrate);
        return choices;
    }

    // A target that only desecration gives (a lord mod) is still ahead and is not this stage's.
    private static bool LordSlotReserved(CraftAnalysis current, CraftTarget full, CraftTarget stage)
    {
        var normal = current.Pool.Normal.Select(m => m.LadderKey).ToHashSet();
        var whole = full.Whole ?? full.Ladders;
        return current.Pool.Desecrated.Any(m =>
            whole.Contains(m.LadderKey) && !stage.Ladders.Contains(m.LadderKey) && !normal.Contains(m.LadderKey));
    }

    // Cost of bringing back a collected target that Chaos removed (the first non-fractured one is removed).
    public static PlanChoice? Recovery(CraftAnalysis current, CraftTarget target, Func<string, double?> price)
    {
        if (current.Item.Rarity != "Rare")
            return null;
        var kept = NextStep.ReachedLadders(current, target);
        var index = current.Mods.Select((m, i) => (m, i))
            .FirstOrDefault(x => x.m.Mod.Origin != ModOrigin.Fractured && x.m.Match != null && kept.Contains(x.m.Match.LadderKey));
        if (index.m == null)
            return null;
        var item = current.Item with { Mods = current.Item.Mods.Where((_, i) => i != index.i).ToList() };
        var without = CraftAnalysis.Create(item, current.Pool);
        return ForStage(without, target, new HashSet<string> { index.m.Match!.LadderKey }, price, out _, risky: false);
    }
}
