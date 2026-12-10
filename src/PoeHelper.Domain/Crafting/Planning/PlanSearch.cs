namespace PoeHelper.Domain.Crafting;

// Depth-first search over target orders. Each stage takes the cheapest safe action for one more target; the item after
// a stage is one sandbox run of it. Greedy "cheap first" leaves the rare target for last, when there is more to protect,
// so the most expensive target goes first and other orders are tried while the evaluation budget lasts.
internal sealed partial class PlanSearch
{
    private const int EvaluateBudget = 12;
    private const int MaxOthers = 3;
    private static readonly Phrase DivineGoal = Phrase.Of(PhraseKey.DivineGoal);

    private readonly CraftAnalysis _analysis;
    private readonly CraftTarget _target;
    private readonly int _goal;
    private readonly Func<string, double?> _price;
    private readonly int _seed;
    private readonly CancellationToken _ct;
    private readonly bool _fracture;
    private readonly bool _restart;
    private readonly Random _rng;
    private readonly int _start;
    private readonly List<TargetGroup> _groups;
    private readonly List<PlanStage> _stages = [];
    private int _budget;
    private TargetGroup? _prefer;
    private GoalPlanResult? _best;
    private GoalPlanResult? _partial;

    public PlanSearch(CraftAnalysis analysis, CraftTarget target, int goal, Func<string, double?> price, int seed, bool fracture,
        CancellationToken ct)
    {
        _analysis = analysis;
        _target = target;
        _goal = goal;
        _price = price;
        _seed = seed;
        _ct = ct;
        _fracture = fracture;
        _restart = analysis.Item.Rarity == "Normal";
        _rng = new Random(seed);
        _start = NextStep.Reached(analysis, target);
        _groups = PlanTargets.Groups(analysis, target);
        // Each target beyond three opens more orders and more dead ends (a slot taken too early): widen the search for them.
        _budget = EvaluateBudget + 8 * Math.Max(0, goal - 3);
    }

    private ModPool Pool => _analysis.Pool;

    public GoalPlanResult Build()
    {
        Search(_analysis, 0);
        var path = _best ?? _partial;
        if (path == null || path.Stages.Count == 0)
            return path ?? new GoalPlanResult(_start, _goal, [], 0, Phrase.Of(PhraseKey.SandboxMissedGoal));
        // Divine rerolls every value, so value thresholds are met at the very end.
        if (path.Stopped == null && PlanChoices.Divine(CraftAnalysis.Create(path.Stages[^1].After, Pool), _target, _price, evenIfMet: true) is { } divine)
            path = path with
            {
                Stages = [.. path.Stages,
                    new PlanStage(divine, path.Stages[^1].Reached, path.Stages[^1].After, DivineGoal, new HashSet<string>(),
                    divine.Cost!.Value, divine.Expected)],
                Total = path.Total + divine.Cost!.Value,
            };
        // Every order was scored by one random run, so the cheapest is a lucky one: average several runs of it.
        return new PlanAverager(_analysis, _target, path, _price, _seed, _goal, _restart, _ct).Average();
    }

    private void Search(CraftAnalysis current, double cost)
    {
        _ct.ThrowIfCancellationRequested();
        var collected = NextStep.ReachedLadders(current, _target);
        if (collected.Count >= _goal)
        {
            if (_best == null || cost < _best.Total)
                _best = new GoalPlanResult(_start, _goal, [.. _stages], cost, null);
            return;
        }
        if (_best != null && cost >= _best.Total)
            return;
        var (children, why) = Children(current, collected);
        PlanStage? fractureStage = null;
        if (_fracture && FracturePlan.Choice(current, _target, _goal, _price, cost, _restart) is { } fc)
            fractureStage = new PlanStage(fc, 0, current.Item, FracturePlan.Goal(fc, _restart), new HashSet<string>(), fc.Cost!.Value, fc.Expected);
        // A target marked for Fracturing: collect it first (Regal may come between), then only the fracture.
        if (_fracture && _target.FractureFirst(current) is { } fix)
        {
            var have = collected.Contains(fix);
            children = children.Where(c => c.Goal.Ladders.Count == 0 || (!have && c.Goal.Ladders.Contains(fix))).ToList();
            if (!have)
                fractureStage = null;
        }
        if (children.Count == 0 && fractureStage == null)
        {
            Partial(cost, why);
            return;
        }
        var first = true;
        var descended = false;
        if (fractureStage != null && TypicalFracture(current) is { } fr &&
            (fr.Hit || (!_restart && PlanTargets.MaxTargets(CraftAnalysis.Create(fr.Item, Pool), _target) >= _goal)))
        {
            (first, descended) = (false, true);
            var after = CraftAnalysis.Create(fr.Item, Pool);
            Descend(fractureStage with { Reached = NextStep.Reached(after, _target), After = fr.Item }, after, cost + fractureStage.Cost);
        }
        // Slot discipline: a stage may not leave junk in a slot a later target needs when only a risky Annulment could free it.
        // The target the coming fracture fixes is not at risk yet (a miss starts a new base anyway).
        var spare = _fracture ? _target.FractureFirst(current) : null;
        var clearOffered = false;
        // The target a safe clear was made for goes first on the next stage: the slot is free for it, not for another one.
        var prefer = _prefer;
        _prefer = null;
        foreach (var (planned, stageTarget, g, others) in children.OrderByDescending(c => c.Goal == prefer).ThenByDescending(c => c.Choice.Cost))
        {
            if (!first && _budget <= 0)
                break;
            first = false;
            if (Disciplined(current, planned, others, stageTarget, g, spare) is not var (choice, done, broken))
                continue;
            // Every action for this target breaks the rule: free the junk slots first while that is still safe (no collected
            // target of that kind can be stripped), as after a fracture; the target comes on the next stage.
            if (broken.Count > 0 && !clearOffered && SafeClear(current, broken) is { } clear)
            {
                clearOffered = true;
                if (TypicalRun(current, clear.Choice, clear.Target, clear.Goal) is { } cleared)
                {
                    descended = true;
                    var afterClear = CraftAnalysis.Create(cleared.Item, Pool);
                    _prefer = g;
                    Descend(new PlanStage(clear.Choice, NextStep.Reached(afterClear, _target), cleared.Item, clear.Goal.Text, clear.Goal.Ladders,
                        clear.Choice.Cost!.Value, clear.Choice.Expected), afterClear, cost + clear.Choice.Cost!.Value);
                    continue;
                }
            }
            descended = true;
            var after = CraftAnalysis.Create(done.Item, Pool);
            Descend(new PlanStage(choice, NextStep.Reached(after, _target), done.Item, g.Text, g.Ladders, choice.Cost!.Value, choice.Expected),
                after, cost + choice.Cost!.Value);
        }
        // Every sandbox run of every action failed: keep the stages so far, as when nothing applies.
        if (!descended)
            Partial(cost, why);
    }

    private void Partial(double cost, Phrase? why)
    {
        why ??= Phrase.Of(PhraseKey.NoSafeAction);
        if (_partial == null || _stages.Count > _partial.Stages.Count || (_stages.Count == _partial.Stages.Count && cost < _partial.Total))
            _partial = new GoalPlanResult(_start, _goal, [.. _stages], cost, why);
    }

    private void Descend(PlanStage stage, CraftAnalysis after, double cost)
    {
        _stages.Add(stage);
        Search(after, cost);
        _stages.RemoveAt(_stages.Count - 1);
    }

    // Every uncollected target is a candidate next stage; actions are evaluated in parallel (pure, the pool is read-only).
    // Others: the next cheapest actions for the same target, tried in turn when the cheapest one breaks slot discipline.
    private (List<(PlanChoice Choice, CraftTarget Target, TargetGroup Goal, IReadOnlyList<PlanChoice> Others)> Children, Phrase? Why) Children(
        CraftAnalysis current, IReadOnlySet<string> collected)
    {
        var children = new List<(PlanChoice Choice, CraftTarget Target, TargetGroup Goal, IReadOnlyList<PlanChoice> Others)>();
        Phrase? why = null;
        var white = current.Item.Rarity == "Normal";
        var open = _groups.Where(g => !g.Ladders.Overlaps(collected)).ToList();
        _budget -= open.Count;
        var recovery = PlanChoices.Recovery(current, _target, _price);
        var evaluated = open.AsParallel().AsOrdered().WithCancellation(_ct).Select(g =>
        {
            var stageTarget = _target with { Ladders = collected.Concat(g.Ladders).ToHashSet(), Whole = _target.Ladders };
            return (Group: g, Target: stageTarget, Choices: PlanChoices.All(current, stageTarget, _price, white, recovery, _target));
        }).ToList();
        var blocked = new HashSet<AffixKind>();
        foreach (var (g, stageTarget, choices) in evaluated)
        {
            if (choices.Where(c => c.Cost != null).MinBy(c => c.Cost!.Value) is { } choice)
            {
                // The cheapest ones, and the cheapest that adds and removes only the target's kind (it leaves no junk in the other).
                var rest = choices.Where(c => c.Cost != null && c != choice).OrderBy(c => c.Cost!.Value).ToList();
                var own = ClearSlot.KindOf(current, g);
                var others = rest.Take(MaxOthers).Concat(rest.Where(c => own != null && (c.Step.Spec?.Only == own || c.Policy == StagePolicy.AnnulKindLoop)).Take(1))
                    .Distinct().OrderBy(c => c.Cost!.Value).ToList();
                children.Add((choice, stageTarget, g, others));
                // Two mods at once (Greater Exaltation) may leave junk in the slot a later target needs: also try one at a time.
                if (choice.Step.Spec?.Count > 1 &&
                    choices.Where(c => c.Cost != null && c.Step.Spec?.Count <= 1).MinBy(c => c.Cost!.Value) is { } single)
                    children.Add((single, stageTarget, g, []));
            }
            else
            {
                why ??= choices.Count > 0 ? Phrase.Of(PhraseKey.NoCurrencyPrices) : null;
                if (ClearSlot.KindOf(current, g) is { } kind)
                    blocked.Add(kind);
            }
        }
        // A target with no action because its kind is full: free a slot of that kind first. (Clearing earlier, while no
        // target of that kind can be stripped, is cheaper on some items, but one sandbox run per order is too noisy to tell
        // when: offered at every node it made other plans dearer.)
        var kept = _target with { Ladders = collected.ToHashSet(), Whole = _target.Ladders };
        foreach (var kind in blocked)
            if (ClearSlot.Choice(current, kept, kind, _price) is { } clear)
                children.Add((clear, kept, new TargetGroup([], ClearSlot.Goal(kind)), []));
        if (current.Item.Rarity == "Magic" && _price("Regal Orb") is { } regal)
            children.Add((new PlanChoice(new StepResult("Regal Orb", ["Regal Orb"], 1, 0, StepGoal.MakeRare, null, [], false,
                    Spec: new StepSpec(StepAction.Add, Rarity: "Rare")), StagePolicy.Once, [("Regal Orb", 1)], regal),
                kept, new TargetGroup([], Phrase.Of(PhraseKey.MakeRareGoal)), []));
        return (children, why);
    }

    // A lucky run (two targets at once) would leave the path without a stage for the second one,
    // and repeated runs would not reach the goal: prefer a run that adds exactly one target.
    private StageRun? TypicalRun(CraftAnalysis current, PlanChoice choice, CraftTarget stageTarget, TargetGroup g)
    {
        var reachedNow = NextStep.Reached(current, _target);
        StageRun? run = null;
        for (var k = 0; k < 8; k++)
        {
            var attemptRun = StageRunner.Run(current, choice, stageTarget, _rng, _price, ct: _ct);
            if (attemptRun is not { } attempt)
                continue;
            run = attempt;
            if (g.Ladders.Count == 0 || NextStep.Reached(CraftAnalysis.Create(attempt.Item, Pool), _target) <= reachedNow + 1)
                break;
        }
        return run;
    }

    private (CraftItem Item, Dictionary<string, double> Used, bool Hit)? TypicalFracture(CraftAnalysis current)
    {
        var before = NextStep.Reached(current, _target);
        for (var k = 0; k < 20; k++)
            if (FracturePlan.Run(current, _target, _restart ? 200 : 1, _rng, _ct) is { } run &&
                NextStep.Reached(CraftAnalysis.Create(run.Item, Pool), _target) == before)
                return run;
        return null;
    }
}
