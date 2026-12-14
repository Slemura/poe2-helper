using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Services;

// The price plate over the game. A plate shown for Ctrl+Alt+C stays pinned while the cursor stays put,
// so passive hover updates do not replace it.
public sealed class PlatePresenter(IconCache icons, SettingsService settings) : IDisposable
{
    public static readonly TimeSpan PinFor = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan NoteFor = TimeSpan.FromSeconds(3);
    private const int PinCursorTolerance = 40;
    private static readonly string CopiedTitle = Strings.Plate_Copied;

    private readonly PriceOverlay _overlay = new();
    private readonly PriceOverlay _preview = new();
    private DateTime _pinnedUntil;
    private Native.POINT _pinCursor;

    public void Prepare()
    {
        _overlay.Prepare();
        ApplySettings();
    }

    public void ApplySettings()
    {
        var s = settings.Current;
        _overlay.Scale = _preview.Scale = s.PlateScale;
        _overlay.NameScale = _preview.NameScale = s.NameScale;
        _overlay.PlateOpacity = _preview.PlateOpacity = s.Opacity;
        _overlay.Position = s.Position;
        _overlay.FadeIn = s.FadeIn;
        _overlay.Capturable = s.CaptureOverlays;
    }

    public Func<string, ImageSource?> IconsFor(string game) => unit => icons.Get(game, unit);

    public void ShowPrice(PriceView view, string mode, string game, ScreenRect anchor, ScreenRect bounds) =>
        _overlay.ShowPrice(view, mode, IconsFor(game), anchor, bounds);

    public void ShowPinnedPrice(PriceView view, string game, ScreenRect anchor, ScreenRect bounds, Native.POINT cursor)
    {
        _overlay.ShowPrice(view, "Ctrl+Alt+C", IconsFor(game), anchor, bounds);
        Pin(cursor, PinFor);
    }

    public void ShowVerdict(FarmVerdict verdict, string preset, ScreenRect anchor, ScreenRect bounds, Native.POINT cursor)
    {
        _overlay.ShowVerdict(verdict, preset, anchor, bounds);
        Pin(cursor, PinFor);
    }

    public void ShowCopiedNote(string detail, ScreenRect anchor, ScreenRect bounds, Native.POINT cursor, TimeSpan? pinFor = null)
    {
        _overlay.ShowNote(CopiedTitle, detail, anchor, bounds);
        Pin(cursor, pinFor ?? NoteFor);
    }

    public void Hide() => _overlay.HidePlate();

    public bool IsPinned()
    {
        if (DateTime.UtcNow >= _pinnedUntil)
            return false;
        Native.GetCursorPos(out var p);
        if (Math.Abs(p.X - _pinCursor.X) <= PinCursorTolerance && Math.Abs(p.Y - _pinCursor.Y) <= PinCursorTolerance)
            return true;
        _pinnedUntil = default;
        return false;
    }

    public BitmapSource RenderSample(PriceView view, string game, double dpi) => _preview.Render(view, "", IconsFor(game), dpi);

    public void Dispose()
    {
        _overlay.Close();
        _preview.Close();
    }

    private void Pin(Native.POINT cursor, TimeSpan duration)
    {
        _pinnedUntil = DateTime.UtcNow + duration;
        _pinCursor = cursor;
    }
}
