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
    private bool _character;

    [ObservableProperty]
    private IReadOnlyList<UpgradeRow> _rows = [];

    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExtrasVisibility))]
    private string _extras = "";

    [ObservableProperty]
    private Visibility _visibility = Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FoldText), nameof(RowsVisibility), nameof(ExtrasVisibility))]
    private bool _folded;

    public string FoldText => Folded ? Strings.Plan_Unfold : Strings.Plan_Fold;
    public Visibility RowsVisibility => Folded ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ExtrasVisibility => Folded || Extras.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    public void Show(CraftAnalysis? analysis)
    {
        _analysis = analysis;
        Build();
    }

    partial void OnMetricIndexChanged(int value) => Build();
    partial void OnCharacterChanged(bool value) => Build();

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
        var metric = MetricIndex is >= 0 and <= (int)DpsMetric.Critical ? (DpsMetric)MetricIndex : DpsMetric.Total;
        var targets = _analysis == null ? [] : state.Goals.Targets(_analysis.Pool.Page);
        if (_analysis is not { } analysis || WeaponUpgrades.Evaluate(analysis, new DpsView(metric, Character), targets) is not { } report)
        {
            Visibility = Visibility.Collapsed;
            Rows = [];
            return;
        }
        Visibility = Visibility.Visible;
        Summary = UpgradeRowFactory.Summary(report);
        Extras = UpgradeRowFactory.Extras(report);
        Rows = report.Options.Take(MaxRows).Select(o => UpgradeRowFactory.Row(o, metric, targets)).ToList();
    }
}
