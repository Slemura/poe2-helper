using System.Windows;
using System.Windows.Media;
using static PoeHelper.App.ViewModels.Craft.ItemModRowFactory;

namespace PoeHelper.App.ViewModels.Craft;

// The parsed item: name, rarity and its prefixes and suffixes with free slots.
public sealed partial class CraftItemViewModel(CraftState state) : ObservableObject
{
    private static readonly Brush ChangedBrush = FrozenBrush.Of(Color.FromArgb(0x30, 0x66, 0xBB, 0x6A));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HintVisibility))]
    private CraftItem? _item;

    [ObservableProperty]
    private string _title = "";

    [ObservableProperty]
    private Brush _titleBrush = Brushes.Transparent;

    [ObservableProperty]
    private string _info = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SlotsVisibility))]
    private string _slots = "";

    [ObservableProperty]
    private Visibility _framesVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private IReadOnlyList<CraftModRow>? _prefixes;

    [ObservableProperty]
    private IReadOnlyList<CraftModRow>? _suffixes;

    [ObservableProperty]
    private string _prefixCount = "";

    [ObservableProperty]
    private string _suffixCount = "";

    public Visibility HintVisibility => Item == null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SlotsVisibility => Slots.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    // previous: the item before the last sandbox step, to highlight what it added.
    public void Show(CraftAnalysis? analysis, CraftItem? previous)
    {
        var item = Item = state.Item;
        Title = item == null ? "" : item.Rarity == "Rare" && item.Name != item.BaseType ? $"{item.Name}, {item.BaseType}" : item.Name;
        TitleBrush = item == null ? Brushes.Transparent : CraftColors.Rarity(item.Rarity);
        Info = item == null ? "" :
            $"{CraftText.RarityLabel(item.Rarity)} · ilvl {item.ItemLevel}{(item.Corrupted ? Strings.Item_CorruptedSuffix : "")}";
        var (maxPrefixes, maxSuffixes) = item == null ? (0, 0) : CraftAnalysis.Slots(item);
        var hasSlots = item != null && maxPrefixes > 0;
        Slots = item != null && !hasSlots ? Strings.Item_NormalNoAffixes : "";
        FramesVisibility = hasSlots ? Visibility.Visible : Visibility.Collapsed;
        if (item == null || !hasSlots)
        {
            Prefixes = Suffixes = null;
            return;
        }
        var rows = _modRows = Rows(item, analysis);
        _analysis = analysis;
        if (previous != null)
            for (var i = 0; i < rows.Count && i < item.Mods.Count; i++)
                if (!previous.Mods.Contains(item.Mods[i]))
                    rows[i].Background = ChangedBrush;
        Prefixes = Frame(rows, AffixKind.Prefix, maxPrefixes, analysis);
        Suffixes = Frame(rows, AffixKind.Suffix, maxSuffixes, analysis);
        PrefixCount = $"{Prefixes.Count(r => !r.IsEmpty)} / {maxPrefixes}";
        SuffixCount = $"{Suffixes.Count(r => !r.IsEmpty)} / {maxSuffixes}";
    }

    private List<CraftModRow> _modRows = [];
    private CraftAnalysis? _analysis;

    // Marks the mods a step can remove when it picks them by a rule (lowest level, prefix, suffix, desecrated); null clears.
    public void MarkRemoval(StepSpec? spec)
    {
        var picked = spec is { Action: StepAction.Chaos or StepAction.Annul, Remove: not RemoveRule.Any } && _analysis != null
            ? CraftSim.RemovalCandidates(_analysis, spec.Remove).ToHashSet()
            : [];
        for (var i = 0; i < _modRows.Count; i++)
            _modRows[i].Removal = picked.Contains(i);
    }

    private List<CraftModRow> Rows(CraftItem item, CraftAnalysis? analysis)
    {
        var goals = state.Goals;
        var page = analysis?.Pool.Page;
        var targets = page != null ? goals.Targets(page) : new HashSet<string>();
        var normalOnly = page != null ? goals.NormalOnly(page) : new HashSet<string>();
        var tierPick = page != null ? goals.TierPick(page) : new Dictionary<string, int>();
        var minValues = page != null ? goals.MinValues(page) : new Dictionary<string, double>();
        return analysis == null
            ? item.Mods.Select(m => ModRow(new ModInfo(m, null, null, null), targets, normalOnly, tierPick, minValues)).ToList()
            : analysis.Mods.Select(m => ModRow(m, targets, normalOnly, tierPick, minValues)).ToList();
    }
}
