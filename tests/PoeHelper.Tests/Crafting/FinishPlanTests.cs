using PoeHelper.Tests.Golden;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

public class FinishPlanTests
{
    private static readonly AmuletLab Lab = new(5);

    [Fact]
    public void BasesCarryTheBoughtTargetsAndLeaveOneOrTwo()
    {
        var target = GoalPlanGoldenTests.FractureSpiritFive;
        var analysis = AmuletLab.Analyze(Lab.White);
        var goal = PlanTargets.MaxTargets(analysis, target);

        var bases = FinishPlan.Bases(analysis, target, goal);

        Assert.NotEmpty(bases);
        Assert.All(bases, b =>
        {
            Assert.Equal("Rare", b.Item.Rarity);
            Assert.InRange(b.Missing.Count, 1, 2);
            Assert.Equal(b.Bought.Count, NextStep.Reached(AmuletLab.Analyze(b.Item), target));
            Assert.Equal(6 - b.Item.Mods.Count, b.FreePrefixes + b.FreeSuffixes);
        });
        Assert.Contains(bases, b => b.Bought.Count == goal - 1);
    }

    [Fact]
    public void ABaseOneTargetShortIsFinished()
    {
        var target = AmuletLab.Target("to Spirit", "to maximum Life", "to Fire Resistance");
        var analysis = AmuletLab.Analyze(Lab.White);
        var goal = PlanTargets.MaxTargets(analysis, target);
        var start = FinishPlan.Bases(analysis, target, goal).First(b => b.Missing.Count == 1);

        var (finish, _) = FinishPlan.Plan(start, analysis.Pool, target, goal, TestData.Price);

        Assert.Null(finish.Stopped);
        Assert.Equal(goal, finish.Stages.Where(s => s.GoalLadders.Count > 0).Max(s => s.Reached));
        Assert.True(finish.Total > 0);
    }
}
