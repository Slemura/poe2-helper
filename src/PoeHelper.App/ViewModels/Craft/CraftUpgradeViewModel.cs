using System.Windows;

namespace PoeHelper.App.ViewModels.Craft;

// Which affix raises the weapon's damage per second the most; a row becomes a craft target in one click.
public sealed partial class CraftUpgradeViewModel(CraftState state, AffixCatalogViewModel catalog) : ObservableObject
{
    private const int MaxRows = 20;

    private static readonly HashSet<string> AttackPages = ModPages.All
        .Where(p => p.Group == ModPageGroup.Weapons && p.Id is not ("Wands" or "Staves" or "Sceptres" or "Traps"))
        .Select(p => p.Id).ToHashSet();
    private CraftAnalysis? _analysis;

    [ObservableProperty]
    private int _metricIndex;

    [ObservableProperty]
    private bool _character;

    [ObservableProperty]
    private IReadOnlyList<UpgradeRow> _rows = [];

    [ObservableProperty]
    private IReadOnlyList<UpgradeTile> _tiles = [];

    // Why there is nothing to suggest (corrupted, no better affix), else empty.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoteVisibility))]
    private string _note = "";

    // The largest average gain, for the section's tab; empty on an attack weapon class with nothing to rank yet,
    // null when the tab has nothing to show.
    public string? Best { get; private set; }

    public Visibility NoteVisibility => Note.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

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
            // On an attack weapon class the tab stays and says what it needs, so it can be found before an item is.
            Best = AttackPages.Contains(state.Page?.Id ?? "") ? "" : null;
            (Rows, Tiles) = ([], []);
            Note = Best == null ? "" : state.Item switch
            {
                null => Strings.Upgrade_NeedItem,
                { Weapon: null } => Strings.Upgrade_NeedWeaponText,
                _ => "",
            };
            return;
        }
        Best = report.Options.Count > 0 ? UiText.Format(Strings.Upgrade_Best, report.Options[0].AverageGain) : "";
        Tiles = UpgradeRowFactory.Tiles(report);
        Note = UpgradeRowFactory.Note(report);
        Rows = report.Options.Take(MaxRows).Select(o => UpgradeRowFactory.Row(o, metric, targets)).ToList();
    }
}
