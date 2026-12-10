namespace PoeHelper.Domain.Crafting;

// Divine Orb stage: reroll the values until the thresholds are met. Null when they are not met within maxSteps.
internal static class DivineRun
{
    public static StageRun? Run(CraftAnalysis start, CraftTarget target, Random rng, int maxSteps)
    {
        var used = new Dictionary<string, double>();
        var rolled = start.Item;
        for (var k = 0; k < maxSteps; k++)
        {
            used["Divine Orb"] = used.GetValueOrDefault("Divine Orb") + 1;
            rolled = CraftSim.Apply(CraftAnalysis.Create(rolled, start.Pool), new StepSpec(StepAction.Divine), rng).Item;
            if (DivineOdds.Odds(CraftAnalysis.Create(rolled, start.Pool), target) is not { Met: false })
                return new StageRun(rolled, used);
        }
        return null;
    }
}
