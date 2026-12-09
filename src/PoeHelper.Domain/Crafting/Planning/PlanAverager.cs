namespace PoeHelper.Domain.Crafting;

// Reruns the chosen target order (each run picks the stage action for its own item) and averages stage costs over the
// runs that reached the goal. Runs are independent and seeded per index, so the result does not depend on threading.
internal sealed class PlanAverager
{
    private const int Samples = 12;
    private const int MaxRestarts = 50;

    private readonly GoalPlanResult _path;
    private readonly int _seed;
    private readonly IReadOnlyList<PlanStage> _order;
    private readonly int _need;
    private readonly List<TargetGroup> _groups;

    public PlanAverager(CraftAnalysis analysis, CraftTarget target, GoalPlanResult path, Func<string, double?> price,
        int seed, int goal, bool restart, CancellationToken ct)
    {
        Analysis = analysis;
        Target = target;
        Price = price;
        Ct = ct;
        Goal = goal;
        Restart = restart;
        _path = path;
        _seed = seed;
        _order = path.Stages;
        _need = path.Stages.Where(s => s.Choice.Policy != StagePolicy.Divine).Select(s => s.Reached).DefaultIfEmpty(0).Max();
        _groups = PlanTargets.Groups(analysis, target);
    }

    private CraftAnalysis Analysis { get; }
    private CraftTarget Target { get; }
    private Func<string, double?> Price { get; }
    private CancellationToken Ct { get; }
    private int Goal { get; }
    private bool Restart { get; }

    public GoalPlanResult Average()
    {
        var samples = new SampleRun[Samples];
        Parallel.For(0, Samples, new ParallelOptions { CancellationToken = Ct }, k => samples[k] = RunSample(k));
        var done = samples.Where(s => s.Choices != null).ToList();
        var runs = done.Select(s => s.Choices!).ToList();
        var failed = Samples - runs.Count;
        if (runs.Count == 0)
            return _path with { Stopped = _path.Stopped ?? Phrase.Of(PhraseKey.NoRerunReachedGoal), Samples = Samples, Failed = failed };
        // Targets topped up after the path go into the cost of the last stage with a goal.
        var tailTaken = samples.Where(s => s.Choices != null).SelectMany(s => s.Tail).ToList();
        var cleared = samples.Where(s => s.Choices != null).SelectMany(s => s.Cleared).ToList();
        var lastGoal = _order.Select((s, i) => (s, i)).LastOrDefault(x => x.s.GoalLadders.Count > 0).i;
        var stages = _order.Select((stage, i) =>
        {
            var taken = runs.Select(r => r[i]).OfType<PlanChoice>().ToList();
            var typical = taken.GroupBy(c => c.Step.Label).OrderByDescending(g => g.Count()).Select(g => g.First()).FirstOrDefault() ?? stage.Choice;
            // A slot freed on the way to this stage (the run rolled more junk than the path did) is part of its cost.
            var extra = (i == lastGoal ? tailTaken : []).Concat(cleared.Where(c => c.Stage == i).Select(c => c.Choice)).ToList();
            // What the runs spent on this stage, recoveries of stripped targets and new bases included; the actions'
            // own estimates leave out what a stripped target costs later on, so they only stand in when a price is missing.
            var spent = done.Select(s => s.StageSpent[i]).ToList();
            var cost = spent.All(double.IsFinite) ? spent.Average()
                : (taken.Sum(c => c.Cost!.Value) + extra.Sum(c => c.Cost!.Value)) / runs.Count;
            var expected = taken.Concat(extra).SelectMany(c => c.Expected).GroupBy(x => x.Currency)
                .Select(g => (g.Key, g.Sum(x => x.Count) / runs.Count)).ToList();
            return stage with { Choice = typical, Cost = cost, Expected = expected };
        }).ToList();
        return _path with
        {
            Stages = stages,
            Total = stages.Sum(s => s.Cost),
            Samples = Samples,
            Failed = failed,
            Spent = samples.Select(s => s.Spent).OfType<double>().Order().ToList(),
        };
    }

    private SampleRun RunSample(int k)
    {
        var run = new Sample(this, new Random(_seed * 7919 + k));
        var ok = run.Walk();
        var choices = ok && NextStep.Reached(run.Current, Target) >= _need ? run.Choices : null;
        return new SampleRun(choices, run.Tail, run.Cleared, choices != null && !double.IsNaN(run.Cost) ? run.Cost : null, run.StageSpent);
    }

    private sealed record SampleRun(PlanChoice?[]? Choices, List<PlanChoice> Tail, List<(int Stage, PlanChoice Choice)> Cleared, double? Spent,
        double[] StageSpent);

    private sealed class Sample(PlanAverager plan, Random rng)
    {
        private int _restarts;
        private double _passStart;

        public CraftAnalysis Current { get; private set; } = plan.Analysis;
        public PlanChoice?[] Choices { get; } = new PlanChoice?[plan._order.Count];
        public List<PlanChoice> Tail { get; } = [];
        public List<(int Stage, PlanChoice Choice)> Cleared { get; } = [];
        public double Cost { get; private set; }
        public double[] StageSpent { get; } = new double[plan._order.Count];
        private int _stage;

        public bool Walk()
        {
            var order = plan._order;
            for (var i = 0; i < order.Count; i++)
            {
                plan.Ct.ThrowIfCancellationRequested();
                var stage = order[i];
                _stage = i;
                if (stage.Choice.Policy == StagePolicy.Divine && !TopUp())
                    return false;
                if (stage.Choice.Policy == StagePolicy.Fracture)
                {
                    switch (Fracture(i))
                    {
                        case null:
                            return false;
                        case true:
                            i = -1;
                            break;
                    }
                    continue;
                }
                if (StageAction(stage) is not { } action)
                    continue;
                var (choice, stageTarget) = action;
                if (choice == null && Clear(i, stage) && StageAction(stage) is { } again)
                    (choice, stageTarget) = again;
                if (choice == null || StageRunner.Run(Current, choice, stageTarget, rng, plan.Price, ct: plan.Ct) is not { } run)
                    return false;
                Choices[i] = choice;
                Advance(run);
            }
            _stage = Math.Max(0, order.Select((s, i) => (s, i)).LastOrDefault(x => x.s.GoalLadders.Count > 0).i);
            return order[^1].Choice.Policy == StagePolicy.Divine || TopUp();
        }

        // Null: skip the stage (the goal is already there, the item is no longer magic, value thresholds are met).
        private (PlanChoice? Choice, CraftTarget Target)? StageAction(PlanStage stage)
        {
            var target = plan.Target;
            if (stage.Choice.Policy == StagePolicy.Divine)
                return PlanChoices.Divine(Current, target, plan.Price) is { } dc ? (dc, target) : null;
            if (stage.Choice.Policy == StagePolicy.ClearSlot)
            {
                var kept = target with { Ladders = NextStep.ReachedLadders(Current, target).ToHashSet(), Whole = target.Ladders };
                return ClearSlot.Choice(Current, kept, stage.Choice.FillKind!.Value, plan.Price, stage.Choice.FillTo) is { } clear ? (clear, kept) : null;
            }
            if (stage.Choice.Policy == StagePolicy.Once)
                return Current.Item.Rarity == "Magic" ? (stage.Choice, target) : null;
            if (NextStep.ReachedLadders(Current, target).Overlaps(stage.GoalLadders))
                return null;
            // The planned action, picked again for this item (the search chose it for slot discipline, not only the price);
            // the cheapest one when it no longer applies.
            var stageTarget = target with { Ladders = NextStep.ReachedLadders(Current, target).Concat(stage.GoalLadders).ToHashSet(), Whole = target.Ladders };
            var all = PlanChoices.All(Current, stageTarget, plan.Price, Current.Item.Rarity == "Normal",
                PlanChoices.Recovery(Current, target, plan.Price), target).Where(c => c.Cost != null).ToList();
            var choice = PlanChoices.Like(stage.Choice, all) ?? all.MinBy(c => c.Cost!.Value);
            return (choice, stageTarget);
        }

        // The stage has no action because its kind is full of junk: free a slot of that kind first.
        private bool Clear(int i, PlanStage stage)
        {
            var target = plan.Target;
            var kept = target with { Ladders = NextStep.ReachedLadders(Current, target).ToHashSet(), Whole = target.Ladders };
            if (stage.GoalLadders.Count == 0 || ClearSlot.KindOf(Current, new TargetGroup([.. stage.GoalLadders], stage.Goal)) is not { } kind ||
                ClearSlot.Choice(Current, kept, kind, plan.Price) is not { } clear ||
                StageRunner.Run(Current, clear, kept, rng, plan.Price, ct: plan.Ct) is not { } run)
                return false;
            Cleared.Add((i, clear));
            Advance(run);
            return true;
        }

        // False: done with this stage; true: start over on a new base; null: the run failed.
        private bool? Fracture(int i)
        {
            var pool = plan.Analysis.Pool;
            if (FracturePlan.Choice(Current, plan.Target, plan.Goal, plan.Price, Cost - _passStart, plan.Restart) is not { } fc)
                return false;
            if (FracturePlan.Run(Current, plan.Target, 1, rng, plan.Ct) is not { } fr ||
                (!fr.Hit && !plan.Restart && PlanTargets.MaxTargets(CraftAnalysis.Create(fr.Item, pool), plan.Target) < plan.Goal))
                return null;
            var used = PlanChoices.Sum(fr.Used, plan.Price) ?? double.NaN;
            Cost += used;
            StageSpent[i] += used;
            if (!fr.Hit && plan.Restart)
            {
                if (++_restarts > MaxRestarts)
                    return null;
                Current = plan.Analysis;
                _passStart = Cost;
                return true;
            }
            Choices[i] = fc;
            Current = CraftAnalysis.Create(fr.Item, pool);
            return false;
        }

        // Fewer targets than the path had (a stage rolled differently): top up with the cheapest action.
        private bool TopUp()
        {
            var target = plan.Target;
            for (var guard = 0; guard < 6 && NextStep.Reached(Current, target) < plan._need; guard++)
            {
                var reachedLadders = NextStep.ReachedLadders(Current, target);
                var bestTop = plan._groups.Where(g => !g.Ladders.Overlaps(reachedLadders))
                    .Select(g => (Choice: PlanChoices.ForStage(Current, target, g.Ladders, plan.Price, out var st), Target: st))
                    .Where(x => x.Choice != null).MinBy(x => x.Choice!.Cost!.Value);
                if (bestTop.Choice == null || StageRunner.Run(Current, bestTop.Choice, bestTop.Target, rng, plan.Price, ct: plan.Ct) is not { } topRun)
                    return false;
                Tail.Add(bestTop.Choice);
                Advance(topRun);
            }
            return NextStep.Reached(Current, target) >= plan._need;
        }

        private void Advance(StageRun run)
        {
            var used = PlanChoices.Sum(run.Used, plan.Price) ?? double.NaN;
            Cost += used;
            StageSpent[_stage] += used;
            Current = CraftAnalysis.Create(run.Item, plan.Analysis.Pool);
        }
    }
}
