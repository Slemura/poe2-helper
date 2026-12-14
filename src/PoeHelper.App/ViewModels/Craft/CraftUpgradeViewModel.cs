using System.Windows;

namespace PoeHelper.App.ViewModels.Craft;

public sealed record UpgradeRow(string Label, string Detail, string Gain, string Ladder, bool CanTarget);

// Which affix raises the weapon's damage per second the most; a row becomes a craft target in one click.
public sealed partial class CraftUpgradeViewModel(CraftState state, AffixCatalogViewModel catalog) : ObservableObject
{
    private const int MaxRows = 20;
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

    // The largest average gain, for the section's tab; null when the item is not an attack weapon.
    public string? Best { get; private set; }

    public Visibility ExtrasVisibility => Extras.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    public void Show(CraftAnalysis? analysis)
    {
        _analysis = analysis;
        Build();
    }

    partial void OnMetricIndexChanged(int value) => Build();
    partial void OnCharacterChanged(bool value) => Build();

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
            Best = null;
            Rows = [];
            return;
        }
        Best = report.Options.Count > 0 ? UiText.Format(Strings.Upgrade_Best, report.Options[0].AverageGain) : "";
        Summary = UpgradeRowFactory.Summary(report);
        Extras = UpgradeRowFactory.Extras(report);
        Rows = report.Options.Take(MaxRows).Select(o => UpgradeRowFactory.Row(o, metric, targets)).ToList();
    }
}
