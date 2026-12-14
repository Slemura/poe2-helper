using static PoeHelper.App.Formatting.CraftText;

namespace PoeHelper.App.ViewModels.Craft;

// "Next step": every applicable action with its chance to hit a target, its risk and the price per attempt and per hit.
public sealed partial class CraftStepsViewModel(CraftState state, CraftPricing pricing) : ObservableObject
{
    private sealed record Priced(StepResult Result, double? Cost, double? PerHit, string? Note, MissLoop? Loop);

    // The last evaluation: hundreds of milliseconds on a white base with targets, and the tab is rebuilt for other
    // reasons too (icons arriving, sandbox log, prices). Same item, page and target give the same steps.
    private (CraftItem Item, ModPool Pool, string Target, IReadOnlyList<StepResult> Steps)? _last;

    [ObservableProperty]
    private IReadOnlyList<TextPart> _summary = [];

    [ObservableProperty]
    private IReadOnlyList<CraftStepRow>? _rows;

    public void Show(CraftAnalysis? analysis)
    {
        if (analysis == null)
        {
            (Summary, Rows) = ([Strings.Steps_NeedItem], null);
            return;
        }
        if (analysis.Item.Corrupted)
        {
            (Summary, Rows) = ([Strings.Steps_Corrupted], null);
            return;
        }
        var hasTargets = state.Goals.Targets(analysis.Pool.Page).Count > 0;
        var query = pricing.Query;
        var priced = Evaluate(analysis).Select(r => Price(r, hasTargets, query)).ToList();
        // One strategy only: the one with the cheapest hit (without prices, the best chance per orb).
        var bestPlan = priced.Where(x => x.Result.Plan != null)
            .OrderBy(x => x.PerHit ?? double.MaxValue).ThenByDescending(x => x.Result.Good).Select(x => x.Result).FirstOrDefault();
        priced = priced.Where(x => x.Result.Plan == null || x.Result == bestPlan).ToList();
        var grouped = priced.OrderBy(x => Order(x.Result, hasTargets));
        // The chosen order inside each group; without targets there is no chance or price per hit to sort by.
        var sorted = !hasTargets ? grouped.ThenBy(x => x.Cost ?? double.MaxValue)
            : state.Sort switch
            {
                StepSort.Chance => grouped.ThenByDescending(x => x.Result.Good).ThenBy(x => x.PerHit ?? double.MaxValue),
                StepSort.Attempt => grouped.ThenBy(x => x.Cost ?? double.MaxValue).ThenByDescending(x => x.Result.Good),
                _ => grouped.ThenBy(x => x.PerHit ?? double.MaxValue).ThenByDescending(x => x.Result.Good).ThenBy(x => x.Cost ?? double.MaxValue),
            };
        Rows = sorted
            .Select(x => StepRowFactory.Row(x.Result, x.Cost, x.PerHit, x.Note, x.Loop, hasTargets, v => pricing.Money(v, query),
                pricing.Icons(x.Result.Currencies, query)))
            .ToList();
        Summary = hasTargets
            ? TargetSummary(priced, query)
            : [Strings.Steps_MarkTargets];
    }

    private IReadOnlyList<StepResult> Evaluate(CraftAnalysis analysis)
    {
        var target = state.Target(analysis.Pool);
        var key = CraftPlanViewModel.Key(analysis, target);
        if (_last is { } last && ReferenceEquals(last.Item, analysis.Item) && ReferenceEquals(last.Pool, analysis.Pool) && last.Target == key)
            return last.Steps;
        var steps = NextStep.Evaluate(analysis, target).ToList();
        _last = (analysis.Item, analysis.Pool, key, steps);
        return steps;
    }

    private static int Order(StepResult r, bool hasTargets) => r.Unavailable != null ? 9 : r.Plan != null ? (hasTargets ? 0 : 3)
        : r.Spec?.Action == StepAction.Divine ? 0 : r.GoodLabel switch { StepGoal.Target => 0, StepGoal.FixTarget => 1, _ => 2 };

    // Per hit: attempt / chance; a strategy costs what it costs; Exalted and bones include clearing the miss.
    private static Priced Price(StepResult r, bool hasTargets, PriceQuery? query)
    {
        var cost = r.Plan is { } plan ? CraftPricing.PlanCost(plan, query) : CraftPricing.CurrencyCost(r.Currencies, query);
        if (cost == null || r.Good <= 0 || r.Unavailable != null)
            return new(r, cost, null, null, null);
        if (r.Plan != null)
            return new(r, cost, cost, null, null);
        if (r.Loops is not { } loops || !hasTargets)
            return new(r, cost, cost / r.Good, null, null);
        if (loops.Count == 0)
            return new(r, cost, cost / r.Good, Strings.Steps_NoMissLoop, null);
        var best = loops.Select(l => (Loop: l, Total: CraftPricing.PlanCost(l.Expected, query))).Where(x => x.Total != null).MinBy(x => x.Total!.Value);
        if (best.Loop == null)
            return new(r, cost, cost / r.Good, UiText.Format(Strings.Steps_NoMissLoopPrice, string.Join(" / ", loops.Select(l => GameNames.Of(l.How)))), null);
        return new(r, cost, best.Total, Strings.Steps_WithMissLoop, best.Loop);
    }

    private List<TextPart> TargetSummary(List<Priced> priced, PriceQuery? query)
    {
        var adds = priced.Where(x => x.Result.Unavailable == null && x.Result.Good > 0 && (x.Result.GoodLabel == StepGoal.Target || x.Result.Plan != null)).ToList();
        if (adds.Count == 0)
            return [Strings.Steps_NoAction];
        IReadOnlyList<TextPart> Money(double value) => pricing.Money(value, query);
        // Best chance among single attempts (a strategy's chance is per orb); on a tie, the cheaper one.
        var best = adds.Where(x => x.Result.Plan == null)
            .OrderByDescending(x => x.Result.Good).ThenBy(x => x.PerHit ?? double.MaxValue).FirstOrDefault();
        var cheapest = adds.Where(x => x.PerHit != null).MinBy(x => x.PerHit!.Value);
        if (cheapest == null)
            return best != null ? [UiText.Format(Strings.Steps_BestChanceNoPrices, best.Result.Label.Text(), Percent(best.Result.Good))] : [];
        List<TextPart> summary = [UiText.Format(Strings.Steps_Cheapest, cheapest.Result.Label.Text()), .. Money(cheapest.PerHit!.Value), Strings.Steps_PerHitEnd];
        if (best != null && best.Result != cheapest.Result && best.Result.Good > cheapest.Result.Good + 1e-9)
        {
            summary = [.. summary, UiText.Format(Strings.Steps_BestChance, best.Result.Label.Text(), Percent(best.Result.Good))];
            if (best.PerHit is { } bestPerHit && bestPerHit > cheapest.PerHit.Value * 1.05)
                summary = [.. summary, Strings.Steps_BestPerHit, .. Money(bestPerHit), UiText.Format(Strings.Steps_Dearer, Times(bestPerHit / cheapest.PerHit.Value))];
            summary = [.. summary, "."];
        }
        return [.. summary, Strings.Steps_PerHitHint];
    }
}
