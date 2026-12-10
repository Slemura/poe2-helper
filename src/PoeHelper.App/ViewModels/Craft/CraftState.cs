namespace PoeHelper.App.ViewModels.Craft;

public enum CraftRefresh { All, Targets, Catalog, Layout, Steps }

public enum StepSort { PerHit, Chance, Attempt }

// State shared by the craft panels; the craft view model rebuilds them when it changes.
public sealed partial class CraftState(CraftGoals goals) : ObservableObject
{
    private static readonly string[] Kinds = ["all", "prefix", "suffix"];
    private static readonly string[] Sources = ["all", "orbs", "desecration", "essence"];

    [ObservableProperty]
    private string _ilvlText = "";

    [ObservableProperty]
    private int _kindIndex;

    [ObservableProperty]
    private int _sourceIndex;

    [ObservableProperty]
    private string _search = "";

    // The order of the step list: by price per hit, by chance, by price per attempt.
    [ObservableProperty]
    private int _sortIndex;

    // The prefix and suffix tables are hidden for a while (the next-step panel takes their place).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TablesToggleText))]
    private bool _tablesHidden;

    public string TablesToggleText => TablesHidden ? Strings.Steps_ShowTables : Strings.Steps_HideTables;

    [RelayCommand]
    private void ToggleTables() => TablesHidden = !TablesHidden;

    [ObservableProperty]
    private string _status = UiText.Format(Strings.Craft_Intro, Strings.Poe2Db_Source);

    public CraftGoals Goals => goals;
    public ModPage? Page { get; set; }
    public ModPool? Pool { get; set; }
    public CraftItem? Item { get; set; }
    public bool Quiet { get; set; }

    public int? Ilvl => int.TryParse(IlvlText.Trim(), out var l) && l > 0 ? l : null;
    public StepSort Sort => SortIndex is >= 0 and <= (int)StepSort.Attempt ? (StepSort)SortIndex : StepSort.PerHit;
    public string Kind => KindIndex is >= 0 and < 3 ? Kinds[KindIndex] : "all";
    public string Source => SourceIndex is >= 0 and < 4 ? Sources[SourceIndex] : "all";

    public event Action<CraftRefresh>? RefreshRequested;

    public CraftAnalysis? Analysis() => Pool != null && Item != null ? CraftAnalysis.Create(Item, Pool) : null;

    public CraftTarget Target(ModPool pool) => goals.Target(pool);

    public void Refresh(CraftRefresh what = CraftRefresh.All)
    {
        if (!Quiet)
            RefreshRequested?.Invoke(what);
    }

    public void SelectKind(string kind) => KindIndex = Math.Max(0, Array.IndexOf(Kinds, kind));

    partial void OnIlvlTextChanged(string value) => Refresh();
    partial void OnKindIndexChanged(int value) => Refresh(CraftRefresh.Layout);
    partial void OnSourceIndexChanged(int value) => Refresh(CraftRefresh.Catalog);
    partial void OnSortIndexChanged(int value) => Refresh(CraftRefresh.Steps);
}
