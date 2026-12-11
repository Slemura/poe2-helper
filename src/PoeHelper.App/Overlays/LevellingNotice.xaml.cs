using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Overlays;

public sealed record LevellingNoticeLine(string ItemClass, string Base, int Level);

// "New bases drop from here" over the game, top centre. Like the zone hint: click-through, no focus, not captured.
public partial class LevellingNotice : Window
{
    private IntPtr _hwnd;
    private bool _visible;
    private int _width, _height;

    public LevellingNotice()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            var style = (long)Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE);
            style |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_LAYERED;
            Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(style));
        };
    }

    public void Prepare()
    {
        Root.Opacity = 0;
        Show();
    }

    public void Fill(int areaLevel, IReadOnlyList<LevellingNoticeLine> lines)
    {
        TitleText.Text = Strings.LevellingNotice_Title;
        Lines.Children.Clear();
        foreach (var line in lines)
        {
            var text = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            text.Inlines.Add(new Run(line.ItemClass + ": ") { Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)) });
            text.Inlines.Add(new Run(line.Base) { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            text.Inlines.Add(new Run(UiText.Format(Strings.LevellingNotice_Level, line.Level)) { Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)) });
            Lines.Children.Add(text);
        }
        FooterText.Text = UiText.Format(Strings.LevellingNotice_Footer, areaLevel);
        var dpi = VisualTreeHelper.GetDpi(this);
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _width = (int)Math.Ceiling(Root.DesiredSize.Width * dpi.DpiScaleX);
        _height = (int)Math.Ceiling(Root.DesiredSize.Height * dpi.DpiScaleY);
    }

    public void ShowOver(ScreenRect bounds)
    {
        var x = bounds.Left + (bounds.Right - bounds.Left - _width) / 2;
        var y = bounds.Top + (int)((bounds.Bottom - bounds.Top) * 0.09);
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, x, y, _width, _height, Native.SWP_NOACTIVATE);
        Root.Opacity = 1;
        _visible = true;
    }

    public void HideNotice()
    {
        if (!_visible)
            return;
        _visible = false;
        Root.Opacity = 0;
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 1, 1, Native.SWP_NOACTIVATE);
    }

    public BitmapSource Render(int areaLevel, IReadOnlyList<LevellingNoticeLine> lines)
    {
        Fill(areaLevel, lines);
        Root.Opacity = 1;
        Root.Arrange(new System.Windows.Rect(Root.DesiredSize));
        Root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth), (int)Math.Ceiling(Root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(Root);
        return bitmap;
    }
}
