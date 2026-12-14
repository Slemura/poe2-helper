using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Overlays;

// Click-through, never takes focus. Windows.Graphics.Capture records only the game window, so the plate never
// gets into recognition frames.
public partial class PriceOverlay : Window
{
    private IntPtr _hwnd;

    private readonly PlateContent _content;

    public PriceOverlay()
    {
        InitializeComponent();
        _content = new PlateContent(this);
        Root.RenderTransform = _offset;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            OverlayWindow.Apply(_hwnd, _capturable);
        };
    }

    private bool _capturable;

    // Listed in OBS's "Window Capture" sources (see OverlayWindow). Then the window covers the whole game window
    // and the plate moves inside it, so the OBS source laid over the game capture shows the plate where it is on screen.
    public bool Capturable
    {
        get => _capturable;
        set
        {
            if (value == _capturable)
                return;
            HidePlate();
            _capturable = value;
            _canvas = null;
            _offset.X = _offset.Y = 0;
            OverlayWindow.Apply(_hwnd, value);
        }
    }

    // Capture mode: the game window rect the overlay window now covers, and the plate's place inside it (DIP).
    private ScreenRect? _canvas;
    private readonly TranslateTransform _offset = new();
    private ScreenRect _bounds;

    // Created ahead (shown, transparent) so the first show is instant.
    public void Prepare()
    {
        SetOpacity(0);
        Show();
    }

    public void HidePlate()
    {
        if (!_visible && _pending == null)
            return;
        _visible = false;
        _pending = null;
        _shownKey = null;
        SetOpacity(0);
    }

    private void SetOpacity(double value)
    {
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = value;
    }

    private static readonly Duration FadeDuration = new(TimeSpan.FromMilliseconds(130));

    // The header frame jitters by a couple of pixels between frames: with the same content ignore such moves (WPF units).
    private const double StickyDistance = 10;

    public double Scale { get; set; } = 1;

    public double NameScale { get; set; } = 1;

    public PlatePosition Position { get; set; } = PlatePosition.SideLeft;

    public bool FadeIn { get; set; } = true;

    public double PlateOpacity
    {
        get => _plateOpacity;
        set
        {
            _plateOpacity = value;
            if (_visible && _pending == null)
                SetOpacity(value);
        }
    }

    private double _plateOpacity = 1;

    // The window is always shown; hidden means opacity 0. Hiding is instant, and Windows does not flash
    // the previous window image as it does with Show() after Hide().
    private bool _visible;
    private string? _shownKey;
    private int _x, _y, _width, _height;

    // New content waits for a frame where the window is already transparent, then moves and fades in.
    private (int X, int Y, int Width, int Height)? _pending;
    private int _framesToWait;

    public void ShowPrice(PriceView view, string mode, Func<string, ImageSource?> icon, ScreenRect anchor, ScreenRect bounds) =>
        Present(ContentKey(view, mode, icon), () => _content.Price(view, mode, icon), anchor, bounds);

    public void ShowVerdict(FarmVerdict verdict, string preset, ScreenRect anchor, ScreenRect bounds) =>
        Present(VerdictKey(verdict, preset), () => _content.Verdict(verdict, preset), anchor, bounds);

    // Without it a copy with no price looks like nothing happened.
    public void ShowNote(string title, string detail, ScreenRect anchor, ScreenRect bounds) =>
        Present(string.Join("|", "note", title, detail, Scale, NameScale), () => _content.Note(title, detail), anchor, bounds);

    private void Present(string key, Action fill, ScreenRect anchor, ScreenRect bounds)
    {
        // The same answer arrives ~15 times per second: rebuild only when the content changes.
        var changed = key != _shownKey;
        _bounds = bounds;
        if (changed)
        {
            fill();
            _shownKey = key;
            var dpi = VisualTreeHelper.GetDpi(this);
            Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _width = (int)Math.Ceiling(Root.DesiredSize.Width * dpi.DpiScaleX);
            _height = (int)Math.Ceiling(Root.DesiredSize.Height * dpi.DpiScaleY);
        }
        var (x, y) = PlatePlacement.Position(Position, anchor, bounds, _width, _height, VisualTreeHelper.GetDpi(this));

        if (changed || !_visible && _pending == null)
        {
            // Hide the old plate at once and show the new one after a transparent frame is on screen,
            // otherwise the old content flashes at the new place.
            SetOpacity(0);
            _visible = false;
            if (_pending == null)
                CompositionTarget.Rendering += OnRendering;
            _pending = (x, y, _width, _height);
            _framesToWait = 2;
            return;
        }
        if (_pending != null)
        {
            _pending = (x, y, _width, _height);
            return;
        }

        // Next to the cursor the plate always follows.
        var sticky = Position == PlatePosition.Cursor ? 0 : StickyDistance * VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (Math.Abs(x - _x) > sticky || Math.Abs(y - _y) > sticky)
            Move(x, y, _width, _height);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_pending is not { } target)
        {
            CompositionTarget.Rendering -= OnRendering;
            return;
        }
        if (--_framesToWait > 0)
            return;
        CompositionTarget.Rendering -= OnRendering;
        _pending = null;
        Move(target.X, target.Y, target.Width, target.Height);
        _visible = true;
        if (FadeIn)
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, _plateOpacity, FadeDuration));
        else
            SetOpacity(_plateOpacity);
    }

    private void Move(int x, int y, int width, int height)
    {
        (_x, _y) = (x, y);
        if (!_capturable)
        {
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, width, height, Native.SWP_NOACTIVATE);
            return;
        }
        // The plate stays inside the game window (PlatePlacement clamps it), so it always fits the canvas.
        var b = _bounds;
        if (_canvas != b)
        {
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, b.Left, b.Top, b.Width, b.Height, Native.SWP_NOACTIVATE);
            _canvas = b;
        }
        var dpi = VisualTreeHelper.GetDpi(this);
        _offset.X = (x - b.Left) / dpi.DpiScaleX;
        _offset.Y = (y - b.Top) / dpi.DpiScaleY;
    }

    private string ContentKey(PriceView view, string mode, Func<string, ImageSource?> icon) => string.Join("|",
        view.Tier, view.Detail, view.Trend, view.LowData, mode, Scale, NameScale,
        string.Join(";", view.Parts.Select(p => $"{p.Amount} {p.Unit} {icon(p.Unit) != null}")));

    public BitmapSource Render(PriceView view, string mode, Func<string, ImageSource?> icon, double scale = 1.5) =>
        Render(() => _content.Price(view, mode, icon), scale);

    public BitmapSource RenderNote(string title, string detail, double scale = 1.5) => Render(() => _content.Note(title, detail), scale);

    public BitmapSource RenderVerdict(FarmVerdict verdict, string preset, double scale = 1.5) =>
        Render(() => _content.Verdict(verdict, preset), scale);

    private RenderTargetBitmap Render(Action fill, double scale)
    {
        fill();
        SetOpacity(_plateOpacity);
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Root.Arrange(new System.Windows.Rect(Root.DesiredSize));
        Root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth * scale), (int)Math.Ceiling(Root.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(Root);
        return bitmap;
    }

    private string VerdictKey(FarmVerdict v, string preset) => string.Join("|", "farm", preset, v.Ok, v.Best?.Part.Label.Text(),
        string.Join(";", (v.Best?.Problems ?? []).Select(p => p.Text())), string.Join(";", v.Mods.Select(m => $"{m.Mark} {m.Text}")), Scale, NameScale);
}
