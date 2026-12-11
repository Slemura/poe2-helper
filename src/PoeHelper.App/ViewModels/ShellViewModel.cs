using System.Windows.Media;
using System.Windows.Threading;

namespace PoeHelper.App.ViewModels;

public sealed partial class ShellViewModel : ObservableObject
{
    private static readonly double[] UiScales = [0.9, 1, 1.1, 1.2, 1.3, 1.4, 1.5, 1.75, 2];

    private readonly SettingsService _settings;
    private readonly DispatcherTimer _iconRefresh = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private bool _applyingScale;

    [ObservableProperty]
    private int _uiScaleIndex = -1;

    public ShellViewModel(LiveStatus status, HomeViewModel home, CatalogViewModel catalog, PlateViewModel plate,
        DebugViewModel debug, FarmViewModel farm, CraftViewModel craft, LevellingViewModel levelling, PriceCatalog prices, IconCache icons,
        SettingsService settings)
    {
        _settings = settings;
        (Status, Home, Catalog, Plate, Debug, Farm, Craft, Levelling) = (status, home, catalog, plate, debug, farm, craft, levelling);
        var dispatcher = Dispatcher.CurrentDispatcher;
        prices.Changed += () => dispatcher.BeginInvoke(() =>
        {
            home.Update();
            catalog.Refresh();
            foreach (var game in NinjaGame.All)
                if (prices.Query(game.Id) is { } q)
                    icons.Prefetch(game.Id, q.Index.CurrencyIcons);
        });
        // Currency icons arrive in a burst: redraw the samples (and the catalog, if it lacked them) once it settles,
        // since rebuilding the catalog means thousands of rows and a lost scroll position.
        _iconRefresh.Tick += (_, _) =>
        {
            _iconRefresh.Stop();
            plate.RefreshSamples();
            if (catalog.IconsMissing)
                catalog.Refresh(force: true);
        };
        icons.Loaded += () => dispatcher.BeginInvoke(() =>
        {
            _iconRefresh.Stop();
            _iconRefresh.Start();
        });
        ApplyUiScale(settings.Current.UiScale);
    }

    public LiveStatus Status { get; }
    public HomeViewModel Home { get; }
    public FarmViewModel Farm { get; }
    public CraftViewModel Craft { get; }
    public LevellingViewModel Levelling { get; }
    public CatalogViewModel Catalog { get; }
    public PlateViewModel Plate { get; }
    public DebugViewModel Debug { get; }

    public IReadOnlyList<string> UiScaleLabels { get; } = UiScales.Select(x => $"{x * 100:0}%").ToList();

    public void StepUiScale(int direction)
    {
        var current = _settings.Current.UiScale;
        var next = direction > 0
            ? UiScales.Where(x => x > current + 0.001).DefaultIfEmpty(UiScales[^1]).First()
            : UiScales.Where(x => x < current - 0.001).DefaultIfEmpty(UiScales[0]).Last();
        ApplyUiScale(next);
    }

    public void ResetUiScale() => ApplyUiScale(1);

    partial void OnUiScaleIndexChanged(int value)
    {
        if (!_applyingScale && value >= 0)
            ApplyUiScale(UiScales[value]);
    }

    // One ScaleTransform in the application resources: tooltips (their own windows) see it too.
    private void ApplyUiScale(double scale)
    {
        scale = Math.Clamp(scale, AppSettings.MinUiScale, AppSettings.MaxUiScale);
        var transform = new ScaleTransform(scale, scale);
        transform.Freeze();
        System.Windows.Application.Current.Resources["UiScaleTransform"] = transform;
        var changed = Math.Abs(_settings.Current.UiScale - scale) > 0.001;
        _settings.Current.UiScale = scale;
        _applyingScale = true;
        UiScaleIndex = Array.FindIndex(UiScales, x => Math.Abs(x - scale) < 0.001);
        _applyingScale = false;
        if (changed)
            _settings.SaveLater();
    }
}
