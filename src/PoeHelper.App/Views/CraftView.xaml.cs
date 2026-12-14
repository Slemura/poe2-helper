using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace PoeHelper.App.Views;

public partial class CraftView
{
    private const double StackedBelow = 860;

    public CraftView()
    {
        InitializeComponent();
        foreach (var table in new[] { CraftPrefixTable, CraftSuffixTable })
        {
            table.TargetChanged += (ladder, on) => Model?.Catalog.SetTarget(ladder, on);
            table.NormalOnlyChanged += (ladder, on) => Model?.Catalog.SetNormalOnly(ladder, on);
            table.FractureChanged += (ladder, on) => Model?.Catalog.SetFracture(ladder, on);
            table.TierChanged += (ladder, tier) => Model?.Catalog.SetTier(ladder, tier);
            table.MinValueChanged += (ladder, text) => Model?.Catalog.SetMinValue(ladder, text);
        }
        ItemPanel.ModHovered += (row, ladder) => TableFor(row.Kind).Highlight(ladder, row.FromEssence);
        ItemPanel.ModClicked += OnModClicked;
        DataContextChanged += (_, e) => OnDataContextChanged(e);
    }

    private CraftViewModel? Model => DataContext as CraftViewModel;

    private void OnDataContextChanged(DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CraftViewModel old)
            old.State.PropertyChanged -= OnStateChanged;
        if (e.NewValue is not CraftViewModel model)
            return;
        model.State.PropertyChanged += OnStateChanged;
        if (model.ItemWidth is { } width)
            CraftItemColumn.Width = new GridLength(width);
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CraftState.KindIndex))
            LayoutTables();
        if (e.PropertyName == nameof(CraftState.TablesHidden))
            ShowTables();
    }

    // The prefix and suffix tables can be hidden for a while: the next-step panel takes the whole column.
    private void ShowTables()
    {
        var hidden = Model?.State.TablesHidden == true;
        var visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        (CraftTablesCard.Visibility, CraftRowsSplitter.Visibility) = (visibility, visibility);
        CraftTablesRow.MinHeight = hidden ? 0 : 120;
        CraftTablesRow.Height = hidden ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        CraftRowsGap.Height = new GridLength(hidden ? 0 : 12);
        CraftStepsRow.Height = new GridLength(1, GridUnitType.Star);
    }

    private void OnRowsSplitterReset(object sender, MouseButtonEventArgs e)
    {
        CraftTablesRow.Height = new GridLength(1, GridUnitType.Star);
        CraftStepsRow.Height = new GridLength(1, GridUnitType.Star);
    }

    private AffixTable TableFor(AffixKind kind) => kind == AffixKind.Prefix ? CraftPrefixTable : CraftSuffixTable;

    // A mod of the item shows its ladder in the catalog; a free slot narrows the catalog to its kind (again: all).
    private void OnModClicked(CraftModRow row)
    {
        if (Model is not { } model)
            return;
        var state = model.State;
        var kind = row.Kind == AffixKind.Prefix ? "prefix" : "suffix";
        if (row.IsEmpty)
        {
            state.SelectKind(state.Kind == kind ? "all" : kind);
            return;
        }
        if (row.Ladder is not { } ladder)
            return;
        var table = TableFor(row.Kind);
        if (state.Kind != "all" && state.Kind != kind)
            state.SelectKind("all");
        if (table.Reveal(ladder, row.FromEssence))
            return;
        model.Catalog.ClearFilters();
        Dispatcher.BeginInvoke(() =>
        {
            if (!table.Reveal(ladder, row.FromEssence))
                state.Status = Strings.Craft_ModNotInCatalog;
        }, DispatcherPriority.Loaded);
    }

    private void OnSplitterDragged(object sender, DragCompletedEventArgs e)
    {
        var width = CraftItemColumn.ActualWidth;
        CraftItemColumn.Width = new GridLength(width);
        CraftRestColumn.Width = new GridLength(1, GridUnitType.Star);
        CraftViewModel.SaveItemWidth(width);
    }

    private void OnSplitterReset(object sender, MouseButtonEventArgs e)
    {
        CraftItemColumn.Width = new GridLength(0.28, GridUnitType.Star);
        CraftRestColumn.Width = new GridLength(0.72, GridUnitType.Star);
        CraftViewModel.SaveItemWidth(null);
    }

    private void OnTablesSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
            LayoutTables();
    }

    // Side by side; stacked in a narrow window; one table across when filtered to prefixes or suffixes.
    private void LayoutTables()
    {
        var kind = Model?.State.Kind ?? "all";
        var showPrefixes = kind != "suffix";
        var showSuffixes = kind != "prefix";
        CraftPrefixTable.Visibility = showPrefixes ? Visibility.Visible : Visibility.Collapsed;
        CraftSuffixTable.Visibility = showSuffixes ? Visibility.Visible : Visibility.Collapsed;
        var stacked = showPrefixes && showSuffixes && CraftTables.ActualWidth is > 0 and < StackedBelow;
        var sideBySide = showPrefixes && showSuffixes && !stacked;
        var (star, gap, none) = (new GridLength(1, GridUnitType.Star), new GridLength(10), new GridLength(0));
        CraftTables.ColumnDefinitions[0].Width = star;
        CraftTables.ColumnDefinitions[1].Width = sideBySide ? gap : none;
        CraftTables.ColumnDefinitions[2].Width = sideBySide ? star : none;
        CraftTables.RowDefinitions[0].Height = star;
        CraftTables.RowDefinitions[1].Height = stacked ? gap : none;
        CraftTables.RowDefinitions[2].Height = stacked ? star : none;
        Grid.SetColumnSpan(CraftPrefixTable, sideBySide ? 1 : 3);
        Grid.SetColumn(CraftSuffixTable, sideBySide ? 2 : 0);
        Grid.SetColumnSpan(CraftSuffixTable, sideBySide ? 1 : 3);
        Grid.SetRow(CraftSuffixTable, stacked ? 2 : 0);
    }
}
