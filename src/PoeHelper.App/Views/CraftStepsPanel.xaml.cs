using System.Windows;
using System.Windows.Input;

namespace PoeHelper.App.Views;

public partial class CraftStepsPanel
{
    public CraftStepsPanel() => InitializeComponent();

    private void OnCatalogClick(object sender, RoutedEventArgs e) => ComboCatalogWindow.Show(Window.GetWindow(this));

    private void OnFinishClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is CraftViewModel vm)
            FinishWindow.Show(Window.GetWindow(this), vm);
    }

    // The mods the step would remove light up on the item (Chaos + Whittling: the lowest level mod).
    private void OnApplyEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CraftStepRow row } && DataContext is CraftViewModel vm)
            vm.Item.MarkRemoval(row.Result.Spec);
    }

    private void OnApplyLeave(object sender, MouseEventArgs e)
    {
        if (DataContext is CraftViewModel vm)
            vm.Item.MarkRemoval(null);
    }
}
