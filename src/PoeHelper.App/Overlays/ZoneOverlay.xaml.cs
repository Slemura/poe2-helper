using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Overlays;

// PoE 2 campaign zone hint over the game. Like the price plate: click-through, no focus, not in the game window's frames.
public partial class ZoneOverlay : Window
{
    private IntPtr _hwnd;
    private string? _shownKey;
    private bool _visible;
    private int _width, _height;

    public static string Credit => Strings.Zone_Credit;

    public ZoneOverlay()
    {
        InitializeComponent();
        Root.RenderTransform = _offset;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            OverlayWindow.Apply(_hwnd, _capturable);
        };
    }

    private bool _capturable;

    // Listed in OBS's "Window Capture" sources (see OverlayWindow). Then the window covers the whole game window
    // and the hint is placed inside it, so the OBS source laid over the game capture matches the screen.
    public bool Capturable
    {
        get => _capturable;
        set
        {
            if (value == _capturable)
                return;
            HideZone();
            _shownKey = null;
            _capturable = value;
            _canvas = null;
            _offset.X = _offset.Y = 0;
            OverlayWindow.Apply(_hwnd, value);
        }
    }

    // Capture mode: the game window rect the overlay window now covers, and the hint's place inside it (DIP).
    private ScreenRect? _canvas;
    private readonly TranslateTransform _offset = new();

    public void Prepare()
    {
        Root.Opacity = 0;
        Show();
    }

    public void HideZone()
    {
        if (!_visible)
            return;
        _visible = false;
        Root.Opacity = 0;
        // In capture mode the window keeps the game's size, so the OBS source does not jump between sizes.
        if (!_capturable)
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 1, 1, Native.SWP_NOACTIVATE);
    }

    // Null image: still downloading or failed.
    public void ShowZone(ZoneInfo zone, int level, IReadOnlyList<string?> images, ScreenRect bounds)
    {
        var key = string.Join("|", zone.Code, level, string.Join(";", images), bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        if (key == _shownKey && _visible)
            return;
        if (key != _shownKey)
        {
            Fill(zone, level, images, bounds.Bottom - bounds.Top);
            _shownKey = key;
            var dpi = VisualTreeHelper.GetDpi(this);
            Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _width = (int)Math.Ceiling(Root.DesiredSize.Width * dpi.DpiScaleX);
            _height = (int)Math.Ceiling(Root.DesiredSize.Height * dpi.DpiScaleY);
        }
        // Left, below the buff icons: usually empty there (minimap and quests are on the right).
        var width = bounds.Right - bounds.Left;
        var height = bounds.Bottom - bounds.Top;
        var x = bounds.Left + (int)(width * 0.012);
        var y = bounds.Top + (int)(height * 0.13);
        if (_capturable)
        {
            // The window covers the game window and the hint sits inside it, as on screen (see Capturable).
            if (_canvas != bounds)
            {
                Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, Native.SWP_NOACTIVATE);
                _canvas = bounds;
            }
            var dpi = VisualTreeHelper.GetDpi(this);
            _offset.X = (x - bounds.Left) / dpi.DpiScaleX;
            _offset.Y = (y - bounds.Top) / dpi.DpiScaleY;
        }
        else
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, _width, Math.Min(_height, bounds.Bottom - y), Native.SWP_NOACTIVATE);
        Root.Opacity = 1;
        _visible = true;
    }

    private void Fill(ZoneInfo zone, int level, IReadOnlyList<string?> images, int gameHeight)
    {
        TitleText.Text = $"{Act(zone.Act)} · {zone.Name}";
        LevelText.Text = level > 0 ? UiText.Format(Strings.Zone_Level, level) : "";
        LayoutText.Text = zone.Layout ?? "";
        LayoutText.Visibility = zone.Layout != null ? Visibility.Visible : Visibility.Collapsed;
        NotesText.Text = zone.Notes;
        NotesText.Visibility = zone.Notes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Images.Children.Clear();
        // Layout height follows the game window height (DIP), smaller with several images; at most two per row.
        var dpi = VisualTreeHelper.GetDpi(this);
        var gameDip = gameHeight / dpi.DpiScaleY;
        var size = Math.Clamp(gameDip * (images.Count <= 1 ? 0.26 : images.Count == 2 ? 0.21 : 0.19), 120, 320);
        var widths = new List<double>();
        foreach (var file in images.Take(4))
        {
            if (file == null)
            {
                widths.Add(size);
                Images.Children.Add(new Border
                {
                    Width = size,
                    Height = size,
                    Margin = new Thickness(0, 0, 6, 6),
                    Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
                    CornerRadius = new CornerRadius(4),
                    Child = new TextBlock { Text = Strings.Zone_LayoutLoading, Foreground = Brushes.Gray, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                });
                continue;
            }
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelHeight = (int)(size * dpi.DpiScaleY);
                bitmap.UriSource = new Uri(file);
                bitmap.EndInit();
                bitmap.Freeze();
                var width = size * bitmap.PixelWidth / Math.Max(1, bitmap.PixelHeight);
                widths.Add(width);
                Images.Children.Add(new Image { Source = bitmap, Width = width, Height = size, Margin = new Thickness(0, 0, 6, 6), Stretch = Stretch.Uniform });
            }
            catch (Exception e)
            {
                AppLog.Error($"Zone layout {file} could not be opened", e);
            }
        }
        Images.Visibility = Images.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var row = widths.Take(2).Sum(w => w + 6);
        Root.MaxWidth = Math.Max(440, row + Root.Padding.Left + Root.Padding.Right + 2);
        FooterText.Text = UiText.Format(Strings.Zone_Footer, Credit);
    }

    private static string Act(string act) =>
        act.StartsWith("Act ", StringComparison.OrdinalIgnoreCase) ? Strings.Zone_Act + act[4..] : act.Length > 0 ? act : Strings.Zone_Campaign;

    public BitmapSource Render(ZoneInfo zone, int level, IReadOnlyList<string?> images, int gameHeight = 1080, double scale = 1)
    {
        Fill(zone, level, images, gameHeight);
        Root.Opacity = 1;
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Root.Arrange(new System.Windows.Rect(Root.DesiredSize));
        Root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth * scale), (int)Math.Ceiling(Root.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(Root);
        return bitmap;
    }
}
