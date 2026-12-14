using System.Globalization;
using System.Windows;

namespace PoeHelper.App.ViewModels.Craft;

// The stage of the plan the item is at: its number (from 1) and the stage.
public sealed record CurrentPlanStage(int Number, PlanStage Stage, GoalPlanResult Plan);

// "Plan to all targets": stages with the best action at each and the total, computed in the background. The plan is built
// once and then followed: an action on the item moves it along the stages, it does not plan again (that happens when the
// targets, the goal or the base change, or on "Recalculate").
public sealed partial class CraftPlanViewModel(CraftState state, CraftPricing pricing) : ObservableObject, IDisposable
{
    private CancellationTokenSource? _cts;
    private bool _syncingGoal;
    private GoalPlanResult? _plan;
    // The player's slot-careful scheme priced the same way, to compare with the searched path and to follow it instead.
    private GoalPlanResult? _scheme;
    private string? _planKey;
    private string? _buildingKey;

    [ObservableProperty]
    private string _current = "";

    // Off: no plan is computed, only the step hints stay (the player picks by the odds).
    [ObservableProperty]
    private bool _enabled = true;

    public event Action<bool>? EnabledChanged;

    partial void OnEnabledChanged(bool value)
    {
        EnabledChanged?.Invoke(value);
        if (value)
            Recalculate();
        else
            Stop();
    }

    private void Stop()
    {
        _cts?.Cancel();
        (_cts, _plan, _scheme, _planKey, _buildingKey, Current, CurrentStage) = (null, null, null, null, null, "", null);
        (Visibility, SchemeVisibility) = (Visibility.Collapsed, Visibility.Collapsed);
    }

    // The stage list folded: only the header and the current stage stay.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StagesVisibility), nameof(FoldText))]
    private bool _folded;

    public Visibility StagesVisibility => Folded ? Visibility.Collapsed : Visibility.Visible;
    public string FoldText => Folded ? Strings.Plan_Unfold : Strings.Plan_Fold;

    [RelayCommand]
    private void ToggleFold() => Folded = !Folded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SchemeText))]
    private bool _useScheme;

    [ObservableProperty]
    private Visibility _schemeVisibility = Visibility.Collapsed;

    public string SchemeText => UseScheme ? Strings.Plan_UseSearch : Strings.Plan_UseScheme;

    [RelayCommand]
    private void ToggleScheme()
    {
        UseScheme = !UseScheme;
        Show(state.Analysis());
    }

    private GoalPlanResult? Followed => UseScheme && _scheme != null ? _scheme : _plan;

    // The plan shown and its goal, for "where to start the finishing craft".
    public GoalPlanResult? Shown => Followed;
    public int? Goal => GoalIndex >= 0 && GoalIndex < Goals.Count ? Goals[GoalIndex] : null;

    [ObservableProperty]
    private CurrentPlanStage? _currentStage;

    [ObservableProperty]
    private Visibility _visibility = Visibility.Collapsed;

    [ObservableProperty]
    private IReadOnlyList<int> _goals = [];

    [ObservableProperty]
    private int _goalIndex = -1;

    [ObservableProperty]
    private IReadOnlyList<TextPart> _text = [];

    [ObservableProperty]
    private IReadOnlyList<TextPart> _total = [];

    public Visibility GoalChoiceVisibility => Goals.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

    partial void OnGoalsChanged(IReadOnlyList<int> value) => OnPropertyChanged(nameof(GoalChoiceVisibility));

    partial void OnGoalIndexChanged(int value)
    {
        if (!_syncingGoal && value >= 0)
            Recalculate();
    }

    public Visibility CurrentVisibility => Current.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public bool CanRunStage => CurrentStage != null;

    partial void OnCurrentChanged(string value) => OnPropertyChanged(nameof(CurrentVisibility));
    partial void OnCurrentStageChanged(CurrentPlanStage? value) => OnPropertyChanged(nameof(CanRunStage));

    [RelayCommand]
    private void Recalculate()
    {
        (_plan, _scheme, _planKey, _buildingKey) = (null, null, null, null);
        Show(state.Analysis());
    }

    // What the plan was built for: the base and every target setting; the goal is reset by its own choice.
    internal static string Key(CraftAnalysis analysis, CraftTarget target)
    {
        static string Set(IEnumerable<string>? xs) => xs == null ? "" : string.Join(",", xs.Order(StringComparer.Ordinal));
        static string Map<T>(IReadOnlyDictionary<string, T>? m) => m == null ? "" : Set(m.Select(x => $"{x.Key}={x.Value}"));
        return $"{analysis.Pool.Page}|{analysis.Item.ItemLevel}|{Set(target.Ladders)}|{Set(target.NormalOnly)}|{Map(target.MaxTier)}|" +
               $"{Map(target.MinValue)}|{Map(target.ValueTier)}|{target.TopTiers}|{target.Fracture}|{Set(target.Whole)}";
    }

    public void Show(CraftAnalysis? analysis)
    {
        if (!Enabled)
        {
            Stop();
            return;
        }
        var target = analysis == null ? null : state.Target(analysis.Pool);
        if (analysis == null || analysis.Item.Corrupted || target == null || target.Ladders.Count == 0)
        {
            (Visibility, Current, CurrentStage) = (Visibility.Collapsed, "", null);
            return;
        }
        var key = Key(analysis, target);
        if (_plan != null && key == _planKey && pricing.Query is { } known)
        {
            ShowResult(Followed!, known, analysis, target);
            return;
        }
        if (key == _buildingKey && _cts != null)
            return;
        var reached = NextStep.Reached(analysis, target);
        var max = PlanTargets.MaxTargets(analysis, target);
        _cts?.Cancel();
        (_cts, _plan, _scheme, _planKey, _buildingKey, Current, CurrentStage) = (null, null, null, null, null, "", null);
        SchemeVisibility = Visibility.Collapsed;
        if (max - reached < 2)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        // From "current + 2" (+1 is the next step itself) up to all that fit; the choice is kept.
        int? previous = GoalIndex >= 0 && GoalIndex < Goals.Count ? Goals[GoalIndex] : null;
        var goal = previous is { } p && p >= reached + 2 && p <= max ? p : max;
        _syncingGoal = true;
        Goals = Enumerable.Range(reached + 2, max - reached - 1).ToList();
        GoalIndex = goal - reached - 2;
        _syncingGoal = false;
        Visibility = Visibility.Visible;
        Total = [];
        var query = pricing.Query;
        if (query == null)
        {
            Text = [Strings.Plan_NoPrices];
            return;
        }
        Text = [UiText.Format(Strings.Plan_Computing, goal)];
        var cts = _cts = new CancellationTokenSource();
        _buildingKey = key;
        _ = BuildAsync(analysis, target, goal, query, key, cts.Token);
    }

    private async Task BuildAsync(CraftAnalysis analysis, CraftTarget target, int goal, PriceQuery query, string key, CancellationToken ct)
    {
        double? Price(string name) => CraftPricing.CurrencyCost([name], query);
        try
        {
            var planTask = Task.Run(() => GoalPlan.Build(analysis, target, goal, Price, ct: ct), ct);
            var schemeTask = Task.Run(() => Scheme(analysis, target, goal, Price, ct), ct);
            var plan = await planTask;
            var scheme = await schemeTask;
            if (ct.IsCancellationRequested)
                return;
            (_plan, _scheme, _planKey, _buildingKey, _cts) = (plan, scheme, key, null, null);
            SchemeVisibility = scheme != null ? Visibility.Visible : Visibility.Collapsed;
            // The item may have moved on while the plan was built.
            if (state.Analysis() is { } now && state.Target(now.Pool) is { } nowTarget && Key(now, nowTarget) == key)
                ShowResult(Followed!, query, now, nowTarget);
            else
                Show(state.Analysis());
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            (_buildingKey, _cts) = (null, null);
            Text = [Strings.Plan_Failed + e.GetBaseException().Message];
        }
    }

    // The scheme is a comparison: when it does not apply or fails, the searched plan stands alone.
    private static GoalPlanResult? Scheme(CraftAnalysis analysis, CraftTarget target, int goal, Func<string, double?> price, CancellationToken ct)
    {
        try
        {
            return SchemePlan.Build(analysis, target, goal, price, ct: ct) is { Stopped: null, Stages.Count: > 0 } scheme ? scheme : null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    private void ShowResult(GoalPlanResult plan, PriceQuery query, CraftAnalysis now, CraftTarget target)
    {
        double? Price(string name) => CraftPricing.CurrencyCost([name], query);
        var at = PlanFollow.Current(plan, now, target, Price);
        CurrentStage = at < plan.Stages.Count && plan.Stopped == null ? new CurrentPlanStage(at + 1, plan.Stages[at], plan) : null;
        Current = plan.Stopped != null || plan.Stages.Count == 0 ? ""
            : at >= plan.Stages.Count ? Strings.Plan_AllDone
            : PlanFollow.NeedsNewBase(plan.Stages[at], now) ? UiText.Format(Strings.Plan_CurrentNewBase, at + 1)
            : PlanFollow.Action(plan.Stages[at], now, target, Price) is var (choice, _)
                ? UiText.Format(Strings.Plan_Current, at + 1, choice.Step.Label.Text() + How(choice))
                : UiText.Format(Strings.Plan_CurrentStuck, at + 1);
        IReadOnlyList<TextPart> Money(double value) => pricing.Money(value, query);
        static string Count(double n) => n.ToString(n < 10 ? "0.#" : "0", CultureInfo.InvariantCulture);
        var parts = new List<TextPart>();
        foreach (var (stage, i) in plan.Stages.Select((s, i) => (s, i)))
        {
            var what = stage.GoalLadders.Count == 0
                ? $"{stage.Choice.Step.Label.Text()} — {stage.Goal.Text()}"
                : $"«{stage.Goal.Text()}»: {stage.Choice.Step.Label.Text()}{How(stage.Choice)}";
            parts.AddRange([$"{(i > 0 ? "\n" : "")}{(i == at ? "▶ " : "")}{i + 1}. {what} — ≈ ",
                .. Money(stage.Cost),
                UiText.Format(Strings.Plan_StageReached, stage.Reached, string.Join(", ", stage.Expected.Select(x => $"{Count(x.Count)} {GameNames.Of(x.Currency)}")))]);
        }
        if (plan.Stopped != null)
            parts.Add(UiText.Format(Strings.Plan_Stopped, (parts.Count > 0 ? "\n" : ""), plan.Stopped.Text()));
        else if (plan.Failed > 0)
            parts.Add(UiText.Format(Strings.Plan_SomeRunsFailed, plan.Failed, plan.Samples));
        if (plan.Stopped == null && plan.Spent is { Count: >= 2 } spent)
            parts.AddRange([UiText.Format(Strings.Plan_SpentFrom, spent.Count),
                .. Money(spent[0]),
                Strings.Plan_SpentTo,
                .. Money(spent[^1]),
                Strings.Plan_LuckMatters]);
        // The other way, priced by the same runs: the scheme beside the searched path, or the path beside the followed scheme.
        if ((plan == _scheme ? _plan : _scheme) is { Stopped: null } other)
        {
            parts.AddRange([plan == _scheme ? Strings.Plan_SearchLine : Strings.Plan_SchemeLine, .. Money(other.Total)]);
            if (other.Spent is { Count: >= 2 } otherSpent)
                parts.AddRange([UiText.Format(Strings.Plan_CompareRuns, otherSpent.Count), .. Money(otherSpent[0]), Strings.Plan_SpentTo,
                    .. Money(otherSpent[^1])]);
            if (other.Failed > 0)
                parts.Add(UiText.Format(Strings.Plan_CompareFailed, other.Failed, other.Samples));
            parts.Add(".");
        }
        Text = parts;
        Total = plan.Stages.Count == 0 ? []
            : plan.Stopped == null ? ["≈ ", .. Money(plan.Total), UiText.Format(Strings.Plan_TotalToGoal, plan.Goal)]
            : ["≈ ", .. Money(plan.Total), UiText.Format(Strings.Plan_TotalToReached, plan.Stages[^1].Reached)];
    }

    private static string How(PlanChoice choice) => choice.Policy switch
    {
        StagePolicy.AnnulLoop when choice.Step.Unavailable == NextStep.NoSlots => Strings.Plan_How_AnnulFirst,
        StagePolicy.AnnulLoop => Strings.Plan_How_Annul,
        StagePolicy.AnnulKindLoop when choice.Step.Unavailable == NextStep.NoSlots =>
            Strings.Plan_How_AnnulKindFirst,
        StagePolicy.AnnulKindLoop => Strings.Plan_How_AnnulKind,
        StagePolicy.LightLoop => Strings.Plan_How_Light,
        StagePolicy.Repeat => Strings.Plan_How_ToHit,
        StagePolicy.RiskyRepeat => UiText.Format(Strings.Plan_How_Risky, choice.Risk * 100),
        StagePolicy.RiskyOnce or StagePolicy.ClearSlot when choice.Risk > 1e-9 => UiText.Format(Strings.Plan_How_RiskyOnce, choice.Risk * 100),
        StagePolicy.Fresh when choice.Step.Good < 1 - 1e-9 => Strings.Plan_How_Fresh,
        _ => "",
    };

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
