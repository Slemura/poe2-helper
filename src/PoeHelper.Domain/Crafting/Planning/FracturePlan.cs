namespace PoeHelper.Domain.Crafting;

// Fracturing stage: Exalted up to 4 mods, then a Fracturing Orb fixes a random mod (chance = target share).
// On a white base (restart) a miss means a new base and all stages again: cost = (spent + attempt) / chance - spent.
// Otherwise a miss is acceptable only if the fixed junk mod still leaves room for the goal.
public static class FracturePlan
{
    public const string Fracturing = "Fracturing Orb";

    public static PlanChoice? Choice(CraftAnalysis current, CraftTarget target, int goal, Func<string, double?> price, double spent,
        bool restart)
    {
        var item = current.Item;
        if (item.Rarity != "Rare" || current.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured) ||
            price(Fracturing) is not { } fracturing || price("Exalted Orb") is not { } exalted)
            return null;
        var kept = NextStep.ReachedLadders(current, target);
        var targets = target.Fracture is { } fix
            ? (kept.Contains(fix) ? 1 : 0)
            : current.Mods.Count(m => m.Match != null && kept.Contains(m.Match.LadderKey));
        var (maxPrefixes, maxSuffixes) = CraftAnalysis.Slots(item);
        if (targets == 0 || maxPrefixes + maxSuffixes < 4)
            return null;
        var mods = current.Mods.Count;
        var fill = Math.Max(0, 4 - mods);
        var chance = targets / (double)Math.Max(mods, 4);
        var attempt = fill * exalted + fracturing;
        List<(string, double)> expected;
        double cost;
        if (restart)
        {
            cost = (spent + attempt) / chance - spent;
            expected = [("Exalted Orb", fill / chance), (Fracturing, 1 / chance)];
        }
        else
        {
            if (PlanTargets.MaxTargets(current, target, AffixKind.Prefix) < goal || PlanTargets.MaxTargets(current, target, AffixKind.Suffix) < goal)
                return null;
            cost = attempt;
            expected = [("Exalted Orb", fill), (Fracturing, 1)];
        }
        expected = expected.Where(x => x.Item2 > 0).ToList();
        var label = fill > 0 ? Phrase.Of(PhraseKey.FillFourThenFracture, Fracturing) : Fracturing;
        var step = new StepResult(label, fill > 0 ? ["Exalted Orb", Fracturing] : [Fracturing], chance, 0, StepGoal.FixTarget, null, [], false,
            Spec: new StepSpec(StepAction.Fracture));
        return new PlanChoice(step, StagePolicy.Fracture, expected, cost);
    }

    public static Phrase Goal(PlanChoice choice, bool restart) =>
        Phrase.Of(restart ? PhraseKey.FractureGoalRestart : PhraseKey.FractureGoal, choice.Step.Good * 100);

    public static (CraftItem Item, Dictionary<string, double> Used, bool Hit)? Run(CraftAnalysis start, CraftTarget target,
        int attempts, Random rng, CancellationToken ct)
    {
        var pool = start.Pool;
        var used = new Dictionary<string, double>();
        CraftItem? miss = null;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var item = start.Item;
            while (item.Mods.Count < 4)
            {
                used["Exalted Orb"] = used.GetValueOrDefault("Exalted Orb") + 1;
                var added = CraftSim.Apply(CraftAnalysis.Create(item, pool), new StepSpec(StepAction.Add), rng).Item;
                if (added.Mods.Count == item.Mods.Count)
                    return null;
                item = added;
            }
            used[Fracturing] = used.GetValueOrDefault(Fracturing) + 1;
            item = CraftSim.Apply(CraftAnalysis.Create(item, pool), new StepSpec(StepAction.Fracture), rng).Item;
            var after = CraftAnalysis.Create(item, pool);
            var kept = NextStep.ReachedLadders(after, target);
            if (after.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured && m.Match != null && kept.Contains(m.Match.LadderKey) &&
                                    (target.Fracture == null || m.Match.LadderKey == target.Fracture)))
                return (item, used, true);
            miss = item;
        }
        return miss == null ? null : (miss, used, false);
    }
}
