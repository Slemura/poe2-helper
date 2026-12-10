using System.Windows;

namespace PoeHelper.App.Views;

public partial class FinishWindow
{
    private static FinishWindow? _open;

    private FinishWindow(FinishViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        Closed += (_, _) =>
        {
            vm.Dispose();
            if (_open == this)
                _open = null;
        };
    }

    // Counted for the item, targets and goal of the moment: a second click replaces the open window.
    public static void Show(Window? owner, CraftViewModel craft)
    {
        if (craft.State.Analysis() is not { } analysis || craft.Plan.Goal is not { } goal)
            return;
        var target = craft.State.Target(analysis.Pool);
        _open?.Close();
        _open = new FinishWindow(new FinishViewModel(analysis, target, goal, craft.Pricing, craft.Plan.Shown)) { Owner = owner };
        _open.Show();
    }
}
