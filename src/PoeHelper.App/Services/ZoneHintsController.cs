using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace PoeHelper.App.Services;

// PoE 2 campaign zone hints: Client.txt reports the entered area code ("G1_4"), the code gives the layout note and maps
// (Path of Levelling 2). Shown while PoE 2 is in front and the area is a campaign zone (not a town or hideout);
// Ctrl+Alt+Z hides it until the next zone. Game memory is never read, only its log.
public sealed partial class ZoneHintsController(SettingsService settings, WindowMessages messages, ILogger<ZoneHintsController> log)
    : ObservableObject, IDisposable
{
    private const int HotkeyId = 0x5A01;

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly ZoneOverlay _overlay = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private ZoneGuide? _guide;
    private ClientLogTail? _tail;
    private bool _disposed;
    private AreaEntered? _area;
    private ZoneInfo? _zone;
    private string?[] _images = [];
    private bool _hidden;
    private bool _hotkey;
    private int _version;

    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    private string? _license;

    public bool Enabled
    {
        get => settings.Current.ZoneHints;
        set
        {
            settings.Current.ZoneHints = value;
            UpdateHotkey();
            LoadImages();
            UpdateOverlay();
            settings.SaveLater();
        }
    }

    public void ApplyCapture() => _overlay.Capturable = settings.Current.CaptureOverlays;

    public void Start()
    {
        try
        {
            _guide = ZoneGuideData.Load();
        }
        catch (Exception e)
        {
            log.LogError(e, "Zone hints could not be loaded");
            Status = Strings.Zone_HintsFailed;
            return;
        }
        _overlay.Prepare();
        ApplyCapture();
        UpdateHotkey();
        _tail = new ClientLogTail(() => ClientLogLocator.FindPoe2(GameWindow.Find() is { Game: "poe2" } g ? g.ExePath : null));
        _tail.LogChanged += path => _dispatcher.BeginInvoke(() => OnLogChanged(path));
        _tail.AreaEntered += area => _dispatcher.BeginInvoke(() => OnAreaEntered(area));
        _tail.Start();
        _timer.Tick += (_, _) => UpdateOverlay();
        _timer.Start();
        UpdateStatus();
    }

    // Called twice on exit: by the main window and by the DI container that owns this singleton.
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _timer.Stop();
        _tail?.Dispose();
        messages.UnregisterHotKey(HotkeyId);
        _overlay.Close();
    }

    private void OnLogChanged(string? path)
    {
        if (path != null)
            log.LogInformation("Client.txt PoE 2: {Path}", path);
        else
            log.LogInformation("PoE 2 Client.txt is gone, searching again");
        UpdateStatus();
    }

    // Ctrl+Alt+Z is taken only while hints are on: otherwise the combination stays with the game and other programs.
    private void UpdateHotkey()
    {
        if (!messages.IsAttached)
            return;
        var want = settings.Current.ZoneHints && _guide != null;
        if (want == _hotkey)
            return;
        if (!want)
        {
            messages.UnregisterHotKey(HotkeyId);
            _hotkey = false;
            return;
        }
        _hotkey = messages.RegisterHotKey(HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, Native.VK_Z, ToggleHidden);
        if (!_hotkey)
            log.LogError("Ctrl+Alt+Z could not be registered (taken by another program?), error {Error}",
                System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    }

    private void ToggleHidden()
    {
        _hidden = !_hidden;
        UpdateOverlay();
    }

    // The last area from Client.txt, towns and hideouts included (the levelling tab reads its level).
    public AreaEntered? LastArea { get; private set; }

    public event Action<AreaEntered>? AreaChanged;

    private void OnAreaEntered(AreaEntered area)
    {
        LastArea = area;
        AreaChanged?.Invoke(area);
        if (_guide == null)
            return;
        _area = area;
        _zone = ZoneGuide.IsTown(area.Code) ? null : _guide.Find(area.Code);
        _hidden = false;
        if (!area.Initial)
            log.LogInformation("Zone {Code} (level {Level}, seed {Seed}): {Zone}, {Layouts} layouts", area.Code, area.Level, area.Seed,
                _zone?.Name ?? "unknown", _zone?.Images.Count ?? 0);
        LoadImages();
        UpdateStatus();
        UpdateOverlay();
    }

    private void LoadImages()
    {
        var version = ++_version;
        _images = new string?[_zone?.Images.Count ?? 0];
        if (_zone is { } zone && settings.Current.ZoneHints)
            for (var i = 0; i < zone.Images.Count; i++)
                _ = LoadImageAsync(zone, i, version);
    }

    private async Task LoadImageAsync(ZoneInfo zone, int index, int version)
    {
        var file = await _guide!.ImageAsync(zone.Images[index], AppPaths.ZoneLayouts);
        if (version != _version)
            return;
        if (file == null)
            log.LogError("Zone layout {Image} could not be downloaded", zone.Images[index]);
        // A copy: the overlay compares contents, not the reference.
        var images = (string?[])_images.Clone();
        images[index] = file;
        _images = images;
        UpdateOverlay();
    }

    private void UpdateOverlay()
    {
        if (!settings.Current.ZoneHints || _zone == null || _area == null || _hidden ||
            GameWindow.FromForeground() is not { Game: "poe2" } game || Native.IsIconic(game.Hwnd) || game.Width <= 0)
        {
            _overlay.HideZone();
            return;
        }
        _overlay.ShowZone(_zone, _area.Level, _images, game.Screen);
    }

    private void UpdateStatus()
    {
        if (_guide == null)
            return;
        var path = _tail?.LogPath;
        var where = path != null ? $"Client.txt: {path}" : Strings.Zone_ClientLogMissing;
        var zone = _area == null ? "" :
            UiText.Format(Strings.Zone_LastZone, _area.Code, _area.Level, _zone?.Name ?? (ZoneGuide.IsTown(_area.Code) ? Strings.Zone_Town : Strings.Zone_NoHint));
        Status = UiText.Format(Strings.Zone_Summary, where, zone, _guide.Count, ZoneOverlay.Credit);
        License ??= ZoneGuideData.LicenseText();
    }
}
