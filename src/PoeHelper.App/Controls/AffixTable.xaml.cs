using System.Collections;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PoeHelper.App.Controls;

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

    private ObservableCollection<CraftRow>? _rows;

    // Rows grouped by CraftRow.Group. When the same ladders arrive (another item, a sandbox step) the existing rows
    // take the new values and only reorder: rebuilding costs ~50 ms per table and loses scroll and expanded ladder.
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
            Table.ItemsSource = null;
            CountText.Text = "";
            return;
        }
        var rows = value.Cast<CraftRow>().ToList();
        if (_rows != null && TryUpdate(_rows, rows))
            return;
        _rows = new ObservableCollection<CraftRow>(rows);
        var view = new ListCollectionView(_rows);
        // Group order stays fixed when sorting by a column: sorting applies within a group.
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(CraftRow.Group)) { CustomSort = GroupOrder.Instance });
        Table.ItemsSource = view;
        CountText.Text = value.Count.ToString();
    }

    public void Highlight(string? ladder, bool essence = false)
    {
        if (_rows is not { } rows)
            return;
        var target = ladder == null ? null : RowOf(ladder, essence);
        foreach (var row in rows.OfType<CraftRow>())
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

    private static bool TryUpdate(ObservableCollection<CraftRow> current, List<CraftRow> next)
    {
        if (current.Count != next.Count)
            return false;
        var byKey = new Dictionary<string, CraftRow>(current.Count);
        foreach (var row in current)
            if (!byKey.TryAdd(row.Key, row))
                return false;
        var pairs = new List<(CraftRow Old, CraftRow New)>(next.Count);
        foreach (var row in next)
        {
            if (!byKey.Remove(row.Key, out var old) || old.Group.Order != row.Group.Order)
                return false;
            pairs.Add((old, row));
        }
        for (var i = 0; i < pairs.Count; i++)
        {
            var (old, row) = pairs[i];
            if (!ReferenceEquals(old, row))
                old.CopyFrom(row);
            var at = current.IndexOf(old);
            if (at != i)
                current.Move(at, i);
        }
        return true;
    }

    private sealed class GroupOrder : IComparer
    {
        public static readonly GroupOrder Instance = new();

        public int Compare(object? x, object? y) =>
            ((x as CollectionViewGroup)?.Name as SourceGroup)?.Order.CompareTo(((y as CollectionViewGroup)?.Name as SourceGroup)?.Order ?? 0) ?? 0;
    }

    private void OnTargetChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string ladder } box)
            TargetChanged?.Invoke(ladder, box.IsChecked == true);
    }

    private void OnTierChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged bubbles up to the table.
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
