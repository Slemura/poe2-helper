using System.Windows;

namespace PoeHelper.App.Views;

public partial class ComboCatalogWindow
{
    private static ComboCatalogWindow? _open;

    private ComboCatalogWindow()
    {
        InitializeComponent();
        DataContext = new ComboCatalogViewModel();
        Closed += (_, _) => _open = null;
    }

    // One window at a time: a second click brings the open one to the front.
    public static void Show(Window? owner)
    {
        if (_open != null)
        {
            _open.Activate();
            return;
        }
        _open = new ComboCatalogWindow { Owner = owner };
        _open.Show();
    }
}
