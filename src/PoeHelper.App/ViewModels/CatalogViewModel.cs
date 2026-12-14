using System.Windows.Threading;

namespace PoeHelper.App.ViewModels;

// The prices tab: poe.ninja categories and item prices from the loaded index.
public sealed partial class CatalogViewModel : ObservableObject
{
    private readonly PriceCatalog _prices;
    private readonly CatalogRowFactory _factory;
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private PriceQuery? _query;
    private List<CatalogRow> _rows = [];
    // The user picked a game: stop following the running one.
    private bool _gameChosen;
    private bool _settingGame;
    private bool _refreshing;

    [ObservableProperty]
    private int _gameIndex;

    [ObservableProperty]
    private IReadOnlyList<CatalogCategory> _categories = [];

    [ObservableProperty]
    private CatalogCategory? _category;

    [ObservableProperty]
    private string _search = "";

    [ObservableProperty]
    private IReadOnlyList<CatalogRow> _visibleRows = [];

    [ObservableProperty]
    private string _status = "";

    public CatalogViewModel(PriceCatalog prices, IconCache icons, HoverController hover)
    {
        _prices = prices;
        _factory = new CatalogRowFactory(icons, Dispatcher.CurrentDispatcher);
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            ApplyFilter();
        };
        hover.GameInFront += Follow;
        Refresh(force: true);
    }

    private string Game => GameIndex == 1 ? "poe2" : "poe1";

    public bool IconsMissing => _factory.IconsMissing;

    // Rebuild the rows when the game got new prices (or the game changed).
    public void Refresh(bool force = false)
    {
        var query = _prices.Query(Game);
        // A new query also comes with the same prices when the client language changes.
        if (!force && ReferenceEquals(query, _query))
            return;
        _query = query;
        var game = NinjaGame.For(Game);
        Status = query == null
            ? Strings.Prices_Loading
            : UiText.Format(Strings.Catalog_Summary, _prices.League(Game), query.Index.EntryCount, query.Index.DivineValue, game.SmallSymbol);
        _rows = query == null ? [] : _factory.Rows(query, game);

        var selected = Category?.Type;
        var counts = _rows.GroupBy(r => r.Type).ToDictionary(g => g.Key, g => g.Count());
        var categories = new List<CatalogCategory> { new(null, Strings.Catalog_AllCategories, _rows.Count) };
        categories.AddRange(game.ExchangeTypes.Concat(game.StashTypes)
            .Where(counts.ContainsKey)
            .Select(t => new CatalogCategory(t, PhraseText.NinjaCategory(t), counts[t])));
        _refreshing = true;
        Categories = categories;
        Category = categories.FirstOrDefault(c => c.Type == selected) ?? categories[0];
        _refreshing = false;
        ApplyFilter();
    }

    private void Follow(string game)
    {
        if (_gameChosen || game == Game)
            return;
        _settingGame = true;
        GameIndex = game == "poe2" ? 1 : 0;
        _settingGame = false;
        Refresh(force: true);
    }

    partial void OnGameIndexChanged(int value)
    {
        if (_settingGame)
            return;
        _gameChosen = true;
        Refresh(force: true);
    }

    partial void OnCategoryChanged(CatalogCategory? value)
    {
        if (!_refreshing)
            ApplyFilter();
    }

    partial void OnSearchChanged(string value)
    {
        // The search box's clear button sets null.
        if (value is null)
        {
            Search = "";
            return;
        }
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void ApplyFilter()
    {
        var type = Category?.Type;
        var search = Search.Trim();
        VisibleRows = _rows
            .Where(r => type == null || r.Type == type)
            .Where(r => search.Length == 0 || r.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                                           || r.Detail.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.Value)
            .ToList();
    }
}
