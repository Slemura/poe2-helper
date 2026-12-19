using System.Windows;

namespace PoeHelper.App.ViewModels.Craft;

public enum CraftSection { Goals, Steps, Dps }

// The right side of the craft tab shows one section at a time: the affix catalog with the targets, the next steps
// with the plan, or the weapon's DPS upgrades.
public sealed partial class CraftSections : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GoalsVisibility), nameof(StepsVisibility), nameof(DpsVisibility))]
    private int _index;

    [ObservableProperty]
    private string _goalsBadge = "";

    [ObservableProperty]
    private string _dpsBadge = "";

    [ObservableProperty]
    private Visibility _dpsTab = Visibility.Collapsed;

    public CraftSection Current => (CraftSection)Math.Clamp(Index, 0, 2);
    public Visibility GoalsVisibility => Of(CraftSection.Goals);
    public Visibility StepsVisibility => Of(CraftSection.Steps);
    public Visibility DpsVisibility => Of(CraftSection.Dps);

    public void Select(CraftSection section) => Index = (int)section;

    public void Update(int targets, string? dpsBest)
    {
        GoalsBadge = targets > 0 ? targets.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        DpsBadge = dpsBest ?? "";
        DpsTab = dpsBest != null ? Visibility.Visible : Visibility.Collapsed;
        if (dpsBest == null && Current == CraftSection.Dps)
            Select(CraftSection.Steps);
    }

    private Visibility Of(CraftSection section) => Current == section ? Visibility.Visible : Visibility.Collapsed;
}
