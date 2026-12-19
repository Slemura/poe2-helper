using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace PoeHelper.App.Services;

// Passive mode in the UI: hover updates drive the plate, the status texts and the catalog game.
public sealed class HoverController(
    PriceCatalog prices, PlatePresenter plate, LiveStatus status, SettingsService settings, ILoggerFactory loggers) : IDisposable
{
    // The cursor did not move and no header was found: hide only after this many frames in a row
    // (one missed recognition should not blink the plate). A moved cursor hides it at once.
    private const int MissesBeforeHideStill = 2;
    private const int CursorMovedPx = 4;

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly ILogger _log = loggers.CreateLogger<HoverController>();
    private HoverPriceCheck? _check;
    private int _misses;
    private Native.POINT _hitCursor;

    public event Action<string>? GameInFront;

    public ScreenRect? LastHeader { get; private set; }

    public bool Enabled
    {
        get => _check?.Enabled ?? true;
        set
        {
            if (_check == null)
                return;
            _check.Enabled = value;
            if (!value)
                plate.Hide();
            _log.LogInformation("Hover price {State}", value ? "on" : "off");
        }
    }

    public void Start()
    {
        if (!WindowCapture.IsSupported())
        {
            Unavailable(Strings.Hover_NoCapture);
            return;
        }
        var russian = settings.Current.GameLanguage == "ru";
        var ocr = russian ? HeaderOcr.TryCreate("ru") ?? HeaderOcr.TryCreate("ru-RU") : HeaderOcr.TryCreate("en-US");
        if (ocr == null)
        {
            var tag = russian ? "ru-RU" : "en-US";
            Unavailable((russian ? Strings.Hover_NoOcrRu : Strings.Hover_NoOcr) +
                        $"Add-WindowsCapability -Online -Name \"Language.OCR~~~{tag}~0.0.1.0\"");
            return;
        }
        var enabled = _check?.Enabled ?? true;
        _check = new HoverPriceCheck(prices, new GameTooltipSource(ocr), loggers.CreateLogger<HoverPriceCheck>()) { Enabled = enabled };
        _check.Updated += update => _dispatcher.BeginInvoke(() => OnUpdate(update));
        _check.Start();
        _log.LogInformation("Hover OCR language: {Language}", russian ? "ru" : "en-US");
    }

    // The client language changed: OCR in the new language and item names for it.
    public void SetGameLanguage(string language)
    {
        prices.SetLanguage(language);
        _check?.Dispose();
        plate.Hide();
        Start();
    }

    public void Dispose() => _check?.Dispose();

    private void Unavailable(string reason)
    {
        status.Current = reason;
        _log.LogError("{Reason}", reason);
    }

    private void OnUpdate(HoverUpdate u)
    {
        LastHeader = u.Header?.OnScreen;
        UpdateStatus(u);
        if (u.Game != null)
            GameInFront?.Invoke(u.Game.Game);
        if (!plate.IsPinned())
            UpdatePlate(u);
    }

    private void UpdateStatus(HoverUpdate u)
    {
        status.Game = u.Game == null ? HoverStatusText.Format(u.Status)
            : $"{(u.Game.Game == "poe2" ? "PoE 2" : "PoE 1")} · {u.Game.Bounds.Width}×{u.Game.Bounds.Height}";
        if (_check != null)
            status.Performance = _check.Performance;
        if (u.Timing != null)
            status.Timing = UiText.Format(Strings.Hover_Timing, u.Timing.GrabMs, u.Timing.Details);
        if (u.Header is not { } h)
        {
            status.Current = HoverStatusText.Format(u.Status);
            return;
        }
        var text = $"{h.Rarity}: {string.Join(" | ", h.Lines)}";
        status.Current = u.Answer != null && u.Game != null && prices.Query(u.Game.Game) is { } q ? $"{text} → {q.Format(u.Answer)}" : text;
    }

    private void UpdatePlate(HoverUpdate u)
    {
        Native.GetCursorPos(out var cursor);
        if (u.Game == null || u.Header is not { } header)
        {
            var moved = Math.Abs(cursor.X - _hitCursor.X) > CursorMovedPx || Math.Abs(cursor.Y - _hitCursor.Y) > CursorMovedPx;
            if (u.Game == null || moved || ++_misses >= MissesBeforeHideStill)
                plate.Hide();
            return;
        }
        _misses = 0;
        _hitCursor = cursor;
        // Rare, magic and normal items have other tools; a plate would only get in the way.
        // Cut gems are hovered all the time in the skills panel and have no price by name: only lineage gems get a plate.
        if (header.Rarity is "Rare" or "Magic" or "Normal" || header.Rarity == "Gem" && u.Answer?.Kind == "NoPrice")
        {
            plate.Hide();
            return;
        }
        var view = u.Answer != null && prices.Query(u.Game.Game) is { } query
            ? query.View(u.Answer)
            : new PriceView([], Strings.Prices_Loading, PriceTier.None);
        plate.ShowPrice(view, "", u.Game.Game, header.OnScreen, u.Game.Bounds);
    }
}
