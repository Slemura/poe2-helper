using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

[Trait("Category", "Statistical")]
public class GoalPlanTests
{
    private static readonly CraftTarget ThreeTargets = AmuletLab.Target("to Spirit", "to maximum Life", "to Fire Resistance");
    private static readonly CraftTarget SpellAndSpirit = AmuletLab.Target("to Level of all Spell Skills", "to Spirit");

    private readonly AmuletLab _lab = new(5);

    private CraftItem Start(string scenario) => scenario switch
    {
        "rare" => _lab.RareOfTwoExalts(i => i.Mods.Count == 4 && AmuletLab.Reached(i, ThreeTargets) == 0),
        _ => _lab.White,
    };

    private static CraftTarget TargetOf(string scenario) => scenario == "spell" ? SpellAndSpirit : ThreeTargets;

    [Theory]
    [InlineData("white", 3)]
    [InlineData("rare", 3)]
    [InlineData("spell", 2)]
    public void PlanReachesEveryTargetWithEachGoalStageAddingOne(string scenario, int expectedMax)
    {
        var analysis = AmuletLab.Analyze(Start(scenario));
        var target = TargetOf(scenario);

        var max = PlanTargets.MaxTargets(analysis, target);
        var plan = GoalPlan.Build(analysis, target, max, TestData.Price);
        var reached = plan.Stages.Where(s => s.GoalLadders.Count > 0).Select(s => s.Reached).ToList();

        Assert.Equal(expectedMax, max);
        Assert.Null(plan.Stopped);
        Assert.Equal(max, plan.Stages[^1].Reached);
        Assert.True(reached.Zip(reached.Skip(1)).All(p => p.Second > p.First));
    }

    [Theory]
    [InlineData("white")]
    [InlineData("rare")]
    [InlineData("spell")]
    public void PlanIsCheaperOfPlainAndFracturedPaths(string scenario)
    {
        var analysis = AmuletLab.Analyze(Start(scenario));
        var target = TargetOf(scenario);
        var max = PlanTargets.MaxTargets(analysis, target);

        var plan = GoalPlan.Build(analysis, target, max, TestData.Price);
        var plain = GoalPlan.Build(analysis, target, max, TestData.Price, fracture: false);
        var fractured = GoalPlan.Build(analysis, target, max, TestData.Price, fracture: true);
        var cheapest = new[] { plain, fractured }
            .Where(p => p.Stopped == null && (p == plain || p.Stages.Any(s => s.Choice.Policy == StagePolicy.Fracture)))
            .Select(p => p.Total).DefaultIfEmpty(plain.Total).Min();

        Assert.Equal(cheapest, plan.Total, 6);
        Assert.True(plan.Total <= plain.Total + 1e-6);
        // The fractured path is built (and the plan is the cheaper of the two, above). Since Abyssal Echoes stacks with
        // Sinistral Necromancy, Spirit by a bone beats fracturing it here, so which path wins is not fixed.
        if (scenario == "spell")
            Assert.Contains(fractured.Stages, s => s.Choice.Policy == StagePolicy.Fracture);
    }

    [Fact]
    public void EssenceOnlyTargetIsPlannedAsItsOwnStage()
    {
        var rare = Start("rare");
        var enhancement = AmuletLab.Pool.Essence.First(m => m.Name == "Perfect Essence of Enhancement").LadderKey;
        var target = new CraftTarget(AmuletLab.Ladders("to Spirit").Append(enhancement).ToHashSet(), TopTiers: 1);
        var analysis = AmuletLab.Analyze(rare);

        var row = NextStep.Evaluate(analysis, target).First(r => r.Label == "Perfect Essence of Enhancement");
        var plan = GoalPlan.Build(analysis, target, 2, TestData.Price);

        Assert.Null(row.Unavailable);
        Assert.True(row.Good > 0.99);
        Assert.Equal(1, AmuletLab.Reached(_lab.Apply(rare, row.Spec!), target));
        Assert.Equal(2, PlanTargets.MaxTargets(analysis, target));
        // One stage per target (a Fracturing stage that protects Spirit from the essence may come between).
        Assert.Equal(2, plan.Stages.Count(s => s.GoalLadders.Count > 0));
        Assert.Null(plan.Stopped);
    }

    [Fact]
    public void ValueThresholdAddsDivineAsLastStage()
    {
        var target = DivineOdds.WithMinValues(AmuletLab.Target("to Spirit", "to maximum Life"), AmuletLab.Pool, LifeT1Threshold());

        var plan = GoalPlan.Build(AmuletLab.Analyze(_lab.White), target, 2, TestData.Price);

        Assert.Null(plan.Stopped);
        Assert.Equal(StagePolicy.Divine, plan.Stages[^1].Choice.Policy);
    }

    [Fact]
    public void RiskyChaosModelMatchesSandbox()
    {
        var item = _lab.RareOfTwoExalts(i => i.Mods.Count == 4 && NextStep.ReachedLadders(AmuletLab.Analyze(i), SpellAndSpirit).Overlaps(AmuletLab.Ladders("to Spirit")));
        var analysis = AmuletLab.Analyze(item);
        var choice = PlanChoices.ForStage(analysis, SpellAndSpirit, AmuletLab.Ladders("to Level of all Spell Skills"), TestData.Price, out var stageTarget);
        const int runs = 30;

        Assert.Equal(StagePolicy.RiskyRepeat, choice?.Policy);
        var spent = Enumerable.Range(0, runs).Select(_ => StageRunner.Run(analysis, choice!, stageTarget, _lab.Rng, price: TestData.Price))
            .Select(run => PlanChoices.Sum(run!.Used, TestData.Price)!.Value).Average();
        Assert.InRange(spent / choice!.Cost!.Value, 0.5, 2);
    }

    [Theory]
    [InlineData("white")]
    [InlineData("rare")]
    [InlineData("spell")]
    public void PlanTotalIsCloseToMonteCarloOfItsStages(string scenario)
    {
        var start = Start(scenario);
        var target = TargetOf(scenario);
        var analysis = AmuletLab.Analyze(start);
        var max = PlanTargets.MaxTargets(analysis, target);
        var plan = GoalPlan.Build(analysis, target, max, TestData.Price);
        var walker = new PlanWalker(plan, start, target, max, new Random(13));
        const int runs = 80;

        var costs = Enumerable.Range(0, runs).Select(_ => walker.Walk()).ToList();

        Assert.Equal(0, walker.Failed);
        Assert.InRange(costs.Average() / plan.Total, 0.6, 1.6);
    }

    private static Dictionary<string, double> LifeT1Threshold()
    {
        var lifeLadder = AmuletLab.Ladders("to maximum Life");
        var t1 = AmuletLab.Pool.Normal.Where(m => lifeLadder.Contains(m.LadderKey)).MinBy(m => m.Tier)!;
        return new Dictionary<string, double> { [t1.LadderKey] = DivineOdds.FirstRange(t1.Text)!.Value.Hi - 4 };
    }
}
