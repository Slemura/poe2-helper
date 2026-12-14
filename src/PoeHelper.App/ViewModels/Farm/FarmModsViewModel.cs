namespace PoeHelper.App.ViewModels.Farm;

public sealed partial class FarmModsViewModel(FarmModCatalog catalog) : ObservableObject
{
    private FarmPart? _part;

    [ObservableProperty]
    private IReadOnlyList<object>? _prefixRows;

    [ObservableProperty]
    private IReadOnlyList<object>? _suffixRows;

    [ObservableProperty]
    private string _prefixCount = "";

    [ObservableProperty]
    private string _suffixCount = "";

    [ObservableProperty]
    private int _filterIndex;

    [ObservableProperty]
    private string _search = "";

    public event Action? Edited;

    public void Show(FarmPart? part)
    {
        _part = part;
        Refresh();
    }

    public void Refresh()
    {
        if (_part is not { } part || catalog.Rows(part.Item) is not { } rows)
        {
            PrefixRows = SuffixRows = null;
            PrefixCount = SuffixCount = "";
            return;
        }
        var rules = new Dictionary<string, FarmRule>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in part.Rules)
            rules[r.ModKey] = r;
        foreach (var row in rows)
        {
            var rule = rules.GetValueOrDefault(row.Mod.Key);
            if (row.State != rule?.Mode)
                row.State = rule?.Mode;
            row.Min = rule?.Min;
            row.MinEdited -= OnMinEdited;
            row.MinEdited += OnMinEdited;
        }
        ApplyFilter();
    }

    partial void OnFilterIndexChanged(int value) => ApplyFilter();

    // The search box's clear button sets null: every later filter would throw and the mod list would stay empty.
    partial void OnSearchChanged(string value)
    {
        if (value is null)
            Search = "";
        else
            ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_part is not { } part || catalog.Rows(part.Item) is not { } rows)
            return;
        var chosen = FilterIndex == 1;
        var search = Search.Trim();
        var visible = rows.Where(r =>
            (!chosen || r.State != null) &&
            (part.Item != FarmItemKind.Tablet || part.Tablet == null || r.Mod.Tablet == null || r.Mod.Tablet == part.Tablet || r.State != null) &&
            (search.Length == 0 || r.SearchText.Contains(search, StringComparison.OrdinalIgnoreCase))).ToList();
        PrefixRows = FarmUi.Grouped(visible.Where(r => r.Mod.Kind == AffixKind.Prefix).ToList());
        SuffixRows = FarmUi.Grouped(visible.Where(r => r.Mod.Kind == AffixKind.Suffix).ToList());
        UpdateCounts();
    }

    private void UpdateCounts()
    {
        PrefixCount = Count(PrefixRows);
        SuffixCount = Count(SuffixRows);
    }

    private static string Count(IReadOnlyList<object>? items)
    {
        var rows = items?.OfType<FarmModRow>().ToList() ?? [];
        int want = rows.Count(r => r.State == FarmRuleMode.Want), avoid = rows.Count(r => r.State == FarmRuleMode.Avoid);
        return want + avoid == 0 ? $"{rows.Count}" : UiText.Format(Strings.Farm_Counts, want, avoid, rows.Count);
    }

    // object: a recycled row container can briefly hold a section header, and a typed command would throw.
    [RelayCommand]
    private void ToggleWant(object? item)
    {
        if (item is FarmModRow row)
            Toggle(row, FarmRuleMode.Want);
    }

    [RelayCommand]
    private void ToggleAvoid(object? item)
    {
        if (item is FarmModRow row)
            Toggle(row, FarmRuleMode.Avoid);
    }

    private void Toggle(FarmModRow row, FarmRuleMode mode)
    {
        if (_part is not { } part)
            return;
        part.Rules.RemoveAll(r => string.Equals(r.ModKey, row.Mod.Key, StringComparison.OrdinalIgnoreCase));
        var state = row.State == mode ? (FarmRuleMode?)null : mode;
        if (state is { } s)
            part.Rules.Add(new FarmRule(row.Mod.Key, s));
        row.State = state;
        row.Min = null;
        UpdateCounts();
        Edited?.Invoke();
    }

    private void OnMinEdited(FarmModRow row)
    {
        if (_part is not { } part)
            return;
        var index = part.Rules.FindIndex(r =>
            r.Mode == FarmRuleMode.Want && string.Equals(r.ModKey, row.Mod.Key, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || part.Rules[index].Min == row.Min)
            return;
        part.Rules[index] = part.Rules[index] with { Min = row.Min };
        Edited?.Invoke();
    }
}
