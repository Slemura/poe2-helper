using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PoeHelper.App.Controls;

// A section title in the table: rows of one CraftRow.Group follow it.
public sealed class AffixSection(SourceGroup group, int count) : INotifyPropertyChanged
{
    public SourceGroup Group { get; } = group;
    public string Label => Group.Label;

    public int Count
    {
        get => count;
        set
        {
            if (count == value)
                return;
            count = value;
            PropertyChanged?.Invoke(this, new(nameof(Count)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() => Label;
}

public partial class AffixTable : UserControl
{
    public AffixTable() => InitializeComponent();

    public event Action<string, bool>? TargetChanged;

    public event Action<string, bool>? NormalOnlyChanged;

    public event Action<string, bool>? FractureChanged;

    // Tier 0 means the shared threshold.
    public event Action<string, int>? TierChanged;

    public event Action<string, string>? MinValueChanged;

    public string Title
    {
        get => TitleText.Text;
        set => TitleText.Text = value;
    }

    public Brush Accent
    {
        get => Frame.BorderBrush;
        set => Frame.BorderBrush = TitleText.Foreground = CountText.Foreground = value;
    }

    public Brush Fill
    {
        get => Frame.Background;
        set => Frame.Background = value;
    }

    // Rows in the order the catalog gives; the list shows them by section, sorted within a section when a column is.
    private List<CraftRow>? _rows;
    private readonly ObservableCollection<object> _items = [];
    private readonly Dictionary<int, AffixSection> _sections = [];
    private string? _sortKey;
    private bool _sortDescending;

    // When the same ladders arrive (another item, a sandbox step) the existing rows take the new values and only
    // reorder: the list keeps its scroll position and expanded ladder.
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(IList), typeof(AffixTable), new PropertyMetadata(null, (d, e) => ((AffixTable)d).SetRows((IList?)e.NewValue)));

    public IList? ItemsSource
    {
        get => (IList?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    private void SetRows(IList? value)
    {
        if (value == null)
        {
            _rows = null;
            _items.Clear();
            Table.ItemsSource = null;
            CountText.Text = "";
            return;
        }
        var rows = value.Cast<CraftRow>().ToList();
        if (_rows != null && TryUpdate(_rows, rows) is { } kept)
        {
            _rows = kept;
            Sync(Flatten());
            return;
        }
        // Another set of ladders (another class, filter or search): a fresh list, unsorted, scrolled to the top.
        _rows = rows;
        (_sortKey, _sortDescending) = (null, false);
        ShowSortMarks();
        _sections.Clear();
        Table.ItemsSource = null;
        _items.Clear();
        foreach (var item in Flatten())
            _items.Add(item);
        Table.ItemsSource = _items;
        CountText.Text = rows.Count.ToString();
    }

    // Sections in their fixed order, each with its rows.
    private List<object> Flatten()
    {
        var result = new List<object>(_rows!.Count + 8);
        foreach (var group in _rows!.GroupBy(r => r.Group.Order).OrderBy(g => g.Key))
        {
            var rows = Sorted(group.ToList());
            if (!_sections.TryGetValue(group.Key, out var section))
                _sections[group.Key] = section = new AffixSection(rows[0].Group, rows.Count);
            section.Count = rows.Count;
            result.Add(section);
            result.AddRange(rows);
        }
        return result;
    }

    private List<CraftRow> Sorted(List<CraftRow> rows)
    {
        IOrderedEnumerable<CraftRow>? sorted = _sortKey switch
        {
            "target" => By(r => r.IsTarget),
            "text" => By(r => r.Text, StringComparer.CurrentCulture),
            "chance" => By(r => r.ChanceSort),
            "weight" => By(r => r.WeightSort),
            _ => null,
        };
        return sorted?.ToList() ?? rows;

        IOrderedEnumerable<CraftRow> By<T>(Func<CraftRow, T> key, IComparer<T>? comparer = null) =>
            _sortDescending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);
    }

    // Moves the shown items into the new order without recreating the ones that stay.
    private void Sync(List<object> next)
    {
        for (var i = 0; i < next.Count; i++)
        {
            if (i < _items.Count && ReferenceEquals(_items[i], next[i]))
                continue;
            var at = -1;
            for (var j = i + 1; j < _items.Count; j++)
                if (ReferenceEquals(_items[j], next[i]))
                {
                    at = j;
                    break;
                }
            if (at >= 0)
                _items.Move(at, i);
            else
                _items.Insert(i, next[i]);
        }
        while (_items.Count > next.Count)
            _items.RemoveAt(_items.Count - 1);
        CountText.Text = _rows!.Count.ToString();
    }

    // The same ladders: the shown rows copy the new values. Null when the set differs.
    private static List<CraftRow>? TryUpdate(List<CraftRow> current, List<CraftRow> next)
    {
        if (current.Count != next.Count)
            return null;
        var byKey = new Dictionary<string, CraftRow>(current.Count);
        foreach (var row in current)
            if (!byKey.TryAdd(row.Key, row))
                return null;
        var kept = new List<CraftRow>(next.Count);
        foreach (var row in next)
        {
            if (!byKey.Remove(row.Key, out var old) || old.Group.Order != row.Group.Order)
                return null;
            kept.Add(old);
        }
        for (var i = 0; i < kept.Count; i++)
            if (!ReferenceEquals(kept[i], next[i]))
                kept[i].CopyFrom(next[i]);
        return kept;
    }

    public void Highlight(string? ladder, bool essence = false)
    {
        if (_rows is not { } rows)
            return;
        var target = ladder == null ? null : RowOf(ladder, essence);
        foreach (var row in rows)
            row.Highlighted = row == target;
    }

    // False when the row is filtered out.
    public bool Reveal(string ladder, bool essence = false)
    {
        if (RowOf(ladder, essence) is not { } row)
            return false;
        Table.SelectedItem = row;
        Table.UpdateLayout();
        Table.ScrollIntoView(row);
        return true;
    }

    // A base mod and its essence version share the ladder: the item's mod tells which one it is ("Crafted" = essence).
    // The other row only when the preferred one is filtered out.
    private CraftRow? RowOf(string ladder, bool essence) =>
        _rows?.FirstOrDefault(r => r.Ladder == ladder && r.IsEssence == essence) ?? _rows?.FirstOrDefault(r => r.Ladder == ladder);

    // A section title is not a row: it cannot be selected.
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Table.SelectedItem is AffixSection)
            Table.SelectedItem = e.RemovedItems.OfType<CraftRow>().FirstOrDefault();
    }

    private void OnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key } || _rows == null)
            return;
        // The first click: the most likely, heaviest and marked rows first, mods A to Z.
        (_sortKey, _sortDescending) = _sortKey == key ? (key, !_sortDescending) : (key, key != "text");
        ShowSortMarks();
        Sync(Flatten());
    }

    private void ShowSortMarks()
    {
        foreach (var (key, header, text) in new[]
                 {
                     ("target", TargetHeader, Strings.Affix_TargetHeader), ("text", TextHeader, Strings.Affix_ModHeader),
                     ("chance", ChanceHeader, Strings.Affix_ChanceHeader), ("weight", WeightHeader, Strings.Affix_WeightHeader),
                 })
            header.Text = key == _sortKey ? text + (_sortDescending ? " ▼" : " ▲") : text;
    }

    // Column headers stay above their columns when the vertical scroll bar takes part of the width.
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer viewer)
            return;
        var bar = Math.Max(0, viewer.ActualWidth - viewer.ViewportWidth);
        if (Math.Abs(Header.Margin.Right - bar) > 0.5)
            Header.Margin = new Thickness(0, 2, bar, 0);
    }

    private void OnTargetChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string ladder } box)
            TargetChanged?.Invoke(ladder, box.IsChecked == true);
    }

    private void OnTierChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged bubbles up to the list.
        e.Handled = true;
        if (sender is ComboBox { Tag: string ladder, SelectedValue: int tier })
            TierChanged?.Invoke(ladder, tier);
    }

    private void OnMinValueChanged(object sender, TextChangedEventArgs e)
    {
        e.Handled = true;
        if (sender is TextBox { Tag: string ladder } box)
            MinValueChanged?.Invoke(ladder, box.Text);
    }

    private void OnNormalOnlyChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string ladder } box)
            NormalOnlyChanged?.Invoke(ladder, box.IsChecked == true);
    }

    private void OnFractureChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string ladder } box)
            FractureChanged?.Invoke(ladder, box.IsChecked == true);
    }
}
