namespace PoeHelper.Domain.Crafting;

// A plan to several targets, one stage per target. The path with a Fracturing stage (fix the first collected target)
// is searched separately and the cheaper average wins.
public static class GoalPlan
{
    // fracture: for tests, true only searches the Fracturing path, false only the plain one.
    public static GoalPlanResult Build(CraftAnalysis analysis, CraftTarget target, int goal, Func<string, double?> price, int seed = 7,
        bool? fracture = null, CancellationToken ct = default)
    {
        if (fracture == false)
            return Search(analysis, target, goal, price, seed, fracture: false, ct);
        // The player marked a target to fix: only the Fracturing path follows that order.
        if (target.FractureFirst(analysis) != null && price(FracturePlan.Fracturing) != null && price("Exalted Orb") != null)
            return Search(analysis, target, goal, price, seed, fracture: true, ct);
        var plain = fracture == true ? null : Search(analysis, target, goal, price, seed, fracture: false, ct);
        if (plain != null && (analysis.Mods.Any(m => m.Mod.Origin == ModOrigin.Fractured) ||
                              price(FracturePlan.Fracturing) == null || price("Exalted Orb") == null))
            return plain;
        var fractured = Search(analysis, target, goal, price, seed, fracture: true, ct);
        if (plain == null)
            return fractured;
        if (fractured.Stages.All(s => s.Choice.Policy != StagePolicy.Fracture))
            return plain;
        return (fractured.Stopped == null) != (plain.Stopped == null) ? (fractured.Stopped == null ? fractured : plain)
            : fractured.Total < plain.Total ? fractured : plain;
    }

    private static GoalPlanResult Search(CraftAnalysis analysis, CraftTarget target, int goal, Func<string, double?> price, int seed,
        bool fracture, CancellationToken ct) =>
        new PlanSearch(analysis, target, goal, price, seed, fracture, ct).Build();
}
