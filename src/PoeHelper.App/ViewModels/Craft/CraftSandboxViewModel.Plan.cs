using System.Globalization;

namespace PoeHelper.App.ViewModels.Craft;

public sealed partial class CraftSandboxViewModel
{
    [ObservableProperty]
    private bool _stageRunning;

    // The same base with every mod gone (a white item of its type and level): a copied rare to craft from the start.
    [RelayCommand]
    private void ClearBase()
    {
        if (state.Item is not { } item || (item.Rarity == "Normal" && item.Mods.Count == 0) || !Ready())
            return;
        var white = state.Item! with { Rarity = "Normal", Name = item.BaseType, Corrupted = false, Mods = [] };
        Push(white, Strings.Sandbox_ClearBase, Strings.Sandbox_ClearBaseWhy, null, []);
        state.Refresh();
    }

    // Runs the plan's current stage by its own instruction (misses cleaned up, a stripped target brought back) until the
    // stage's goal is there; the journal gets one entry with all the currency it took.
    [RelayCommand]
    private async Task RunStage(CurrentPlanStage? current)
    {
        if (current == null || StageRunning || state.Pool is not { } pool || !Ready())
            return;
        var query = pricing.Query;
        double? Price(string name) => CraftPricing.CurrencyCost([name], query);
        var target = state.Target(pool);
        var analysis = CraftAnalysis.Create(state.Item!, pool);
        if (PlanFollow.NeedsNewBase(current.Stage, analysis))
        {
            await NewBase(current, pool, target, Price, query);
            return;
        }
        var label = UiText.Format(Strings.Sandbox_Stage, current.Number, current.Stage.Choice.Step.Label.Text());
        StageRunning = true;
        state.Status = UiText.Format(Strings.Sandbox_StageRunning, current.Number);
        StageRun? run;
        try
        {
            var rng = new Random(_session.Rng.Next());
            run = await Task.Run(() => PlanFollow.Run(current.Stage, analysis, target, Price, rng));
        }
        finally
        {
            StageRunning = false;
        }
        if (run == null || !ReferenceEquals(state.Item, analysis.Item))
        {
            state.Status = run == null ? UiText.Format(Strings.Sandbox_StageFailed, current.Number) : "";
            state.Refresh();
            return;
        }
        var used = run.Used.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToList();
        var summary = string.Join(", ", used.Select(x => $"{x.Key} ×{x.Value.ToString("0.#", CultureInfo.InvariantCulture)}"));
        Push(run.Item, label, summary, PlanChoices.Sum(run.Used, Price), pricing.Icons(used.Select(x => x.Key), query));
        state.Status = UiText.Format(Strings.Sandbox_StageDone, current.Number, summary);
        state.Refresh();
    }

    // The fracture fixed junk: a new white base, the stages before the fracture again and one more fracture, each in the journal.
    private async Task NewBase(CurrentPlanStage current, ModPool pool, CraftTarget target, Func<string, double?> price, PriceQuery? query)
    {
        if (state.Page is not { } page)
            return;
        // The same base type: its damage stays known without quality, runes or affixes.
        var white = BlankItems.For(page, state.Item!.ItemLevel) with { Weapon = state.Item.Weapon is { } w ? new WeaponDps(w).Bare() : null };
        var before = state.Item;
        StageRunning = true;
        state.Status = UiText.Format(Strings.Sandbox_StageRunning, current.Number);
        List<(int Stage, StageRun Run)> runs;
        try
        {
            var rng = new Random(_session.Rng.Next());
            runs = await Task.Run(() => PlanFollow.Replay(current.Plan, current.Number - 1, CraftAnalysis.Create(white, pool), target, price, rng));
        }
        finally
        {
            StageRunning = false;
        }
        if (!ReferenceEquals(state.Item, before))
            return;
        Push(white, Strings.Sandbox_NewBase, Strings.Sandbox_NewBaseWhy, 0, []);
        foreach (var (stage, run) in runs)
        {
            var used = run.Used.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToList();
            var summary = string.Join(", ", used.Select(x => $"{x.Key} ×{x.Value.ToString("0.#", CultureInfo.InvariantCulture)}"));
            Push(run.Item, UiText.Format(Strings.Sandbox_Stage, stage + 1, current.Plan.Stages[stage].Choice.Step.Label.Text()), summary,
                PlanChoices.Sum(run.Used, price), pricing.Icons(used.Select(x => x.Key), query));
        }
        state.Status = UiText.Format(Strings.Sandbox_NewBaseDone, runs.Count);
        state.Refresh();
    }
}
