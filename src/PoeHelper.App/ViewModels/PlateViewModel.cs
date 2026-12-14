using System.Collections.ObjectModel;
using System.Windows.Media;

namespace PoeHelper.App.ViewModels;

public sealed record PlatePositionOption(PlatePosition Position, string Label);

public sealed record GameLanguageOption(string Code, string Label);

// The plate tab: size and look of the price plate, zone hints, and natural-size samples.
public sealed partial class PlateViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly PlatePresenter _plate;
    private readonly PriceCatalog _prices;
    private readonly IconCache _icons;
    private readonly HoverController _hover;
    private double _dpi = 1;
    private readonly Lazy<FarmViewModel> _farm;

    public PlateViewModel(SettingsService settings, PlatePresenter plate, PriceCatalog prices, IconCache icons, ZoneHintsController zones,
        HoverController hover, Lazy<FarmViewModel> farm)
    {
        _settings = settings;
        _farm = farm;
        _hover = hover;
        _plate = plate;
        _prices = prices;
        _icons = icons;
        Zones = zones;
        var s = settings.Current;
        _plateScale = s.PlateScale;
        _nameScale = s.NameScale;
        _opacity = s.Opacity;
        _fadeIn = s.FadeIn;
        _position = Positions.FirstOrDefault(p => p.Position == s.Position) ?? Positions[0];
        _gameLanguage = GameLanguages.FirstOrDefault(l => l.Code == s.GameLanguage) ?? GameLanguages[0];
    }

    public static IReadOnlyList<GameLanguageOption> GameLanguages { get; } =
    [
        new("en", Strings.GameLanguage_En),
        new("ru", Strings.GameLanguage_Ru),
    ];

    [ObservableProperty]
    private GameLanguageOption _gameLanguage;

    partial void OnGameLanguageChanged(GameLanguageOption value)
    {
        if (_settings.Current.GameLanguage == value.Code)
            return;
        _settings.Current.GameLanguage = value.Code;
        _settings.SaveLater();
        _hover.SetGameLanguage(value.Code);
        // Farm mods are shown in the game's language.
        _farm.Value.ReloadMods();
    }

    public static IReadOnlyList<PlatePositionOption> Positions { get; } =
    [
        new(PlatePosition.Tooltip, Strings.PlatePosition_Above),
        new(PlatePosition.SideLeft, Strings.PlatePosition_Left),
        new(PlatePosition.SideRight, Strings.PlatePosition_Right),
        new(PlatePosition.Cursor, Strings.PlatePosition_Cursor),
        new(PlatePosition.TopCenter, Strings.PlatePosition_TopCenter),
    ];

    public ZoneHintsController Zones { get; }

    public ObservableCollection<ImageSource> Samples { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlateScaleText))]
    private double _plateScale;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameScaleText))]
    private double _nameScale;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpacityText))]
    private double _opacity;

    [ObservableProperty]
    private PlatePositionOption _position;

    [ObservableProperty]
    private bool _fadeIn;

    public string PlateScaleText => $"{PlateScale * 100:0}%";
    public string NameScaleText => $"{NameScale * 100:0}%";
    public string OpacityText => $"{Opacity * 100:0}%";

    public bool ZoneHints
    {
        get => Zones.Enabled;
        set
        {
            Zones.Enabled = value;
            OnPropertyChanged();
        }
    }

    public bool CaptureOverlays
    {
        get => _settings.Current.CaptureOverlays;
        set
        {
            Apply(s => s.CaptureOverlays = value);
            Zones.ApplyCapture();
            OnPropertyChanged();
        }
    }

    public void SetDpi(double dpi)
    {
        _dpi = dpi;
        RefreshSamples();
    }

    public void RefreshSamples()
    {
        var game = _prices.Query("poe2") != null || _icons.Get("poe2", "divine") != null ? "poe2" : "poe1";
        var small = NinjaGame.For(game);
        PriceView[] views =
        [
            new([new MoneyPart("2", small.SmallUnit, small.SmallSymbol)], "Orb of Augmentation", PriceTier.Cheap) { LowData = true },
            new([new MoneyPart("56", small.SmallUnit, small.SmallSymbol)], "Projectile Acceleration III", PriceTier.Normal) { Trend = 35 },
            new([new MoneyPart("3.88", "divine", "div")], "Undying Hate", PriceTier.Valuable) { Trend = -18 },
        ];
        Samples.Clear();
        foreach (var view in views)
            Samples.Add(_plate.RenderSample(view, game, _dpi));
    }

    [RelayCommand]
    private void Reset() => (PlateScale, NameScale, Opacity) = (1, 1, 1);

    partial void OnPlateScaleChanged(double value) => Apply(s => s.PlateScale = value);
    partial void OnNameScaleChanged(double value) => Apply(s => s.NameScale = value);
    partial void OnOpacityChanged(double value) => Apply(s => s.Opacity = value);
    partial void OnPositionChanged(PlatePositionOption value) => Apply(s => s.Position = value.Position);
    partial void OnFadeInChanged(bool value) => Apply(s => s.FadeIn = value);

    private void Apply(Action<AppSettings> change)
    {
        change(_settings.Current);
        _plate.ApplySettings();
        RefreshSamples();
        _settings.SaveLater();
    }
}
