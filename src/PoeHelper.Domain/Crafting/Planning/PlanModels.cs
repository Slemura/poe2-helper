namespace PoeHelper.Domain.Crafting;

public enum StagePolicy { Strategy, AnnulLoop, AnnulKindLoop, LightLoop, Repeat, Fresh, Once, Fracture, RiskyRepeat, Divine, RiskyOnce, ClearSlot }

public sealed record PlanChoice(StepResult Step, StagePolicy Policy, IReadOnlyList<(string Currency, double Count)> Expected, double? Cost,
    int FillTo = 0, double Risk = 0, AffixKind? FillKind = null);

public sealed record PlanStage(PlanChoice Choice, int Reached, CraftItem After, Phrase Goal, IReadOnlySet<string> GoalLadders,
    double Cost, IReadOnlyList<(string Currency, double Count)> Expected);

public sealed record GoalPlanResult(int Start, int Goal, IReadOnlyList<PlanStage> Stages, double Total, Phrase? Stopped,
    int Samples = 1, int Failed = 0, IReadOnlyList<double>? Spent = null)
{
    public IReadOnlyList<(string Currency, double Count)> Totals =>
        Stages.SelectMany(s => s.Expected).GroupBy(x => x.Currency).Select(g => (g.Key, g.Sum(x => x.Count))).ToList();
}

public sealed record StageRun(CraftItem Item, Dictionary<string, double> Used);

public sealed record TargetGroup(HashSet<string> Ladders, Phrase Text);
