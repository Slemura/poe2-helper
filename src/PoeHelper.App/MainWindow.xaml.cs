using System.Windows;
using System.Windows.Input;
using PoeHelper.App.ViewModels;

namespace PoeHelper.App;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;
    private readonly PriceCatalog _prices;
    private readonly SettingsService _settingsService;
    private readonly AppSettings _settings;
    private readonly PlatePresenter _plate;
    private readonly ClipboardController _clipboard;
    private readonly WindowMessages _messages;
    private readonly HoverController _hover;
    private readonly ZoneHintsController _zones;

    public MainWindow(ShellViewModel shell, PriceCatalog prices, SettingsService settings, PlatePresenter plate,
        ClipboardController clipboard, WindowMessages messages, HoverController hover, ZoneHintsController zones)
    {
        (_shell, _prices, _settingsService, _plate, _clipboard, _messages, _hover, _zones) =
            (shell, prices, settings, plate, clipboard, messages, hover, zones);
        _settings = settings.Current;
        DataContext = shell;
        InitializeComponent();
        WindowPlacement.Restore(this, _settings);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _messages.Attach(this);
        _clipboard.Start();
        _plate.Prepare();
        _prices.Language = _settings.GameLanguage;
        _prices.Start();
        _zones.Start();
        _hover.Start();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        WindowPlacement.Save(this);
    }

    protected override void OnClosed(EventArgs e)
    {
        _hover.Dispose();
        _prices.Dispose();
        _zones.Dispose();
        _messages.Dispose();
        _settingsService.Flush();
        _plate.Dispose();
        base.OnClosed(e);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            _shell.StepUiScale(Math.Sign(e.Delta));
            e.Handled = true;
            return;
        }
        base.OnPreviewMouseWheel(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && UiScaleStep(e.Key) is { } step)
        {
            if (step == 0)
                _shell.ResetUiScale();
            else
                _shell.StepUiScale(step);
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private static int? UiScaleStep(Key key) => key switch
    {
        Key.OemPlus or Key.Add => 1,
        Key.OemMinus or Key.Subtract => -1,
        Key.D0 or Key.NumPad0 => 0,
        _ => null,
    };
}
