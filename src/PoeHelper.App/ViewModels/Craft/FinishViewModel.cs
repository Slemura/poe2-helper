using System.Collections.ObjectModel;

namespace PoeHelper.App.ViewModels.Craft;

public sealed record FinishRow(string Buy, string Mods, string Free, string Missing, IReadOnlyList<TextPart> Cost, string Stages,
    double Sort, double Opacity);

// "Where to start the finishing craft": rares with all but one or two targets and the cost of finishing each, computed one
// by one in the background, the cheapest on top.
public sealed partial class FinishViewModel : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource _cts = new();

    [ObservableProperty]
    private string _status = "";

    public FinishViewModel(CraftAnalysis analysis, CraftTarget target, int goal, CraftPricing pricing, GoalPlanResult? whole)
    {
        var query = pricing.Query;
        Scratch = whole is { Stopped: null } && query != null ? [Strings.Finish_Scratch, .. pricing.Money(whole.Total, query)] : [];
        if (query == null)
        {
            Status = Strings.Finish_NoPrices;
            return;
        }
        _ = RunAsync(analysis, target, goal, pricing, query, _cts.Token);
    }

    public ObservableCollection<FinishRow> Rows { get; } = [];

    public IReadOnlyList<TextPart> Scratch { get; }

    private async Task RunAsync(CraftAnalysis analysis, CraftTarget target, int goal, CraftPricing pricing, PriceQuery query,
        CancellationToken ct)
    {
        double? Price(string name) => CraftPricing.CurrencyCost([name], query);
        try
        {
            var bases = await Task.Run(() => FinishPlan.Bases(analysis, target, goal), ct);
            if (bases.Count == 0)
            {
                Status = Strings.Finish_None;
                return;
            }
            for (var i = 0; i < bases.Count; i++)
            {
                Status = UiText.Format(Strings.Finish_Computing, i + 1, bases.Count);
                var start = bases[i];
                var (plan, scheme) = await Task.Run(() => FinishPlan.Plan(start, analysis.Pool, target, goal, Price, ct), ct);
                if (ct.IsCancellationRequested)
                    return;
                Insert(Row(start, plan, scheme, pricing, query));
            }
            Status = UiText.Format(Strings.Finish_Done, bases.Count);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            Status = Strings.Finish_Failed + e.GetBaseException().Message;
        }
    }

    private void Insert(FinishRow row)
    {
        var at = 0;
        while (at < Rows.Count && Rows[at].Sort <= row.Sort)
            at++;
        Rows.Insert(at, row);
    }

    private static FinishRow Row(FinishBase start, GoalPlanResult plan, bool scheme, CraftPricing pricing, PriceQuery query)
    {
        static string Names(IEnumerable<TargetGroup> groups) => string.Join(", ", groups.Select(g => g.Text.Text()));
        var mods = string.Join("\n", start.Item.Mods.Select(m => $"T{m.Tier} {string.Join(" / ", CraftLocal.Of(m).Lines)}"));
        var done = plan.Stopped == null && plan.Stages.Count > 0;
        IReadOnlyList<TextPart> cost = done
            ? ["≈ ", .. pricing.Money(plan.Total, query), scheme ? Strings.Finish_Scheme : ""]
            : [UiText.Format(Strings.Finish_Stopped, plan.Stopped?.Text() ?? "")];
        var stages = done
            ? string.Join("\n", plan.Stages.Select((s, i) => s.GoalLadders.Count == 0
                ? $"{i + 1}. {s.Choice.Step.Label.Text()} — {s.Goal.Text()}"
                : $"{i + 1}. «{s.Goal.Text()}»: {s.Choice.Step.Label.Text()}"))
            : "";
        return new FinishRow(UiText.Format(Strings.Finish_Buy, Names(start.Bought)), mods,
            UiText.Format(Strings.Finish_Free, start.FreePrefixes, start.FreeSuffixes),
            UiText.Format(Strings.Finish_Missing, Names(start.Missing)), cost, stages,
            done ? plan.Total : double.MaxValue, done ? 1 : 0.55);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
