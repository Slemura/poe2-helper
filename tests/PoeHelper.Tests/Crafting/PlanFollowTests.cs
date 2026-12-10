using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

// The player builds a plan once and then follows it: every step runs the current stage by its own instruction,
// a fracture that fixed junk means a new base. The plan is not built again on the way.
[Trait("Category", "Statistical")]
public class PlanFollowTests
{
    [Fact]
    public void FollowingTheAmuletPlanReachesEveryTarget()
    {
        var target = Golden.GoalPlanGoldenTests.FractureSpiritFive;
        var white = AmuletLab.Analyze(new AmuletLab(5).White);
        var plan = GoalPlan.Build(white, target, 5, TestData.Price, fracture: true);
        Assert.Null(plan.Stopped);

        var done = 0;
        for (var seed = 0; seed < 4; seed++)
        {
            var rng = new Random(seed);
            var item = white;
            for (var step = 0; step < 200 && PlanFollow.Current(plan, item, target, TestData.Price) < plan.Stages.Count; step++)
            {
                var at = PlanFollow.Current(plan, item, target, TestData.Price);
                var stage = plan.Stages[at];
                // The fracture fixed junk: a new base, the stages up to the fracture again.
                if (PlanFollow.NeedsNewBase(stage, item))
                {
                    var replay = PlanFollow.Replay(plan, at, white, target, TestData.Price, rng);
                    Assert.Equal(at, replay[^1].Stage);
                    item = CraftAnalysis.Create(replay[^1].Run.Item, item.Pool);
                    continue;
                }
                var run = PlanFollow.Run(stage, item, target, TestData.Price, rng);
                Assert.NotNull(run);
                item = CraftAnalysis.Create(run.Item, item.Pool);
            }
            if (NextStep.Reached(item, target) == 5)
                done++;
        }
        Assert.Equal(4, done);
    }
}

// The player's slot-careful scheme, priced by the same runs as the plan: it applies to a white base with a fracture target
// and reaches every target, without junk in a slot that only a risky Annulment could free.
[Trait("Category", "Statistical")]
public class SchemePlanTests
{
    [Fact]
    public void TheAmuletSchemeReachesEveryTarget()
    {
        var target = Golden.GoalPlanGoldenTests.FractureSpiritFive;
        var white = AmuletLab.Analyze(new AmuletLab(5).White);
        var scheme = SchemePlan.Build(white, target, 5, TestData.Price);
        Assert.NotNull(scheme);
        Assert.Null(scheme.Stopped);
        Assert.Equal(5, scheme.Stages[^1].Reached);
        Assert.Contains(scheme.Stages, s => s.Choice.Policy == StagePolicy.Fracture);
        Assert.True(scheme.Failed <= scheme.Samples / 4, $"{scheme.Failed} of {scheme.Samples} runs failed");
    }
}
