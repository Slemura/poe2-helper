using System.Windows;

namespace PoeHelper.App.ViewModels.Craft;

public sealed record UpgradeRow(string Label, string Detail, string Gain, string Ladder, bool CanTarget);

// Which affix raises the weapon's damage per second the most; a row becomes a craft target in one click.
public sealed partial class CraftUpgradeViewModel(CraftState state, AffixCatalogViewModel catalog) : ObservableObject
{
    private const int MaxRows = 8;
    private CraftAnalysis? _analysis;

    [ObservableProperty]
    private int _metricIndex;

    [ObservableProperty]
    private IReadOnlyList<UpgradeRow> _rows = [];

    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    private Visibility _visibility = Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FoldText), nameof(RowsVisibility))]
    private bool _folded;

    public string FoldText => Folded ? Strings.Plan_Unfold : Strings.Plan_Fold;
    public Visibility RowsVisibility => Folded ? Visibility.Collapsed : Visibility.Visible;

    public void Show(CraftAnalysis? analysis)
    {
        _analysis = analysis;
        Build();
    }

    partial void OnMetricIndexChanged(int value) => Build();

    [RelayCommand]
    private void ToggleFold() => Folded = !Folded;

    [RelayCommand]
    private void MakeTarget(UpgradeRow? row)
    {
        if (row != null)
            catalog.SetTarget(row.Ladder, true);
    }

    private void Build()
    {
        var metric = MetricIndex is >= 0 and <= (int)DpsMetric.Elemental ? (DpsMetric)MetricIndex : DpsMetric.Total;
        if (_analysis is not { } analysis || WeaponUpgrades.Evaluate(analysis, metric) is not { } report)
        {
            Visibility = Visibility.Collapsed;
            Rows = [];
            return;
        }
        Visibility = Visibility.Visible;
        Summary = UiText.Format(Strings.Upgrade_Current, report.Current) +
                  (report.DivineMax - report.Current >= 0.5 ? UiText.Format(Strings.Upgrade_Divine, report.DivineMax) : "") +
                  (report.Options.Count == 0 ? Strings.Upgrade_Nothing : "");
        var targets = state.Goals.Targets(analysis.Pool.Page);
        Rows = report.Options.Take(MaxRows).Select(o => Row(o, targets)).ToList();
    }

    private static UpgradeRow Row(UpgradeOption option, HashSet<string> targets)
    {
        var mod = option.Mod;
        var label = CraftLocal.Text(mod) + mod.Source switch
        {
            AffixSource.Essence => " · " + GameNames.Of(mod.Name),
            AffixSource.Desecrated => " · " + Strings.Upgrade_Desecrated,
            _ => UiText.Format(Strings.Upgrade_Tier, mod.Tier),
        };
        var gain = UiText.Format(Strings.Upgrade_Gain, option.AverageGain, option.MaxGain);
        return new UpgradeRow(label, Detail(option), gain, mod.LadderKey, !targets.Contains(mod.LadderKey));
    }

    private static string Detail(UpgradeOption option)
    {
        var replaced = option.Replaces is { } r ? (CraftLocal.Of(r).Lines is { Count: > 0 } lines ? lines[0] : r.Name ?? "") : "";
        var prefix = option.Mod.Kind == AffixKind.Prefix;
        return option.Way switch
        {
            UpgradeWay.FreeSlot => (prefix ? Strings.Upgrade_FreePrefix : Strings.Upgrade_FreeSuffix) +
                                   (option.ExaltChance is { } p ? UiText.Format(Strings.Upgrade_ExaltChance, p * 100) : ""),
            UpgradeWay.BetterTier => UiText.Format(Strings.Upgrade_BetterTier, replaced, option.Replaces?.Tier),
            UpgradeWay.SameFamily => UiText.Format(Strings.Upgrade_SameFamily, replaced),
            _ => UiText.Format(prefix ? Strings.Upgrade_ReplacePrefix : Strings.Upgrade_ReplaceSuffix, replaced),
        };
    }
}
