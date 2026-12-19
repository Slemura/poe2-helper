using System.Windows;
using System.Windows.Media;

namespace PoeHelper.App.ViewModels.Craft;

public sealed class CraftModRow : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    // Hovering the apply button of a step that removes a mod by a rule (Whittling...): this mod may be the one to go.
    public bool Removal
    {
        get => _removal;
        set
        {
            if (_removal == value)
                return;
            _removal = value;
            PropertyChanged?.Invoke(this, new(nameof(RemovalVisibility)));
        }
    }
    private bool _removal;
    public Visibility RemovalVisibility => Removal ? Visibility.Visible : Visibility.Collapsed;

    public required AffixKind Kind { get; init; }
    public required IReadOnlyList<string> Lines { get; init; }
    public string Detail { get; init; } = "";
    public string? ToolTip { get; init; }
    public Brush CategoryBrush { get; init; } = Brushes.Transparent;
    public Brush? ValueBrush { get; init; }
    public string ChipText { get; init; } = "";
    public Brush ChipFill { get; init; } = CraftColors.LowFill;
    public Brush ChipForeground { get; init; } = CraftColors.LowText;
    public Visibility ChipVisibility => ChipText.Length > 0 ? Visibility.Visible : Visibility.Hidden;
    public double? Roll { get; init; }
    public Visibility RollVisibility => Roll != null ? Visibility.Visible : Visibility.Collapsed;
    // Minimum width so a 0% roll still shows as a dot.
    public GridLength RollWidth => new(Math.Max(Roll ?? 0, 0.03), GridUnitType.Star);
    public GridLength RollRest => new(1 - Math.Max(Roll ?? 0, 0.03), GridUnitType.Star);
    public Brush RollBrush => CraftColors.Roll(Roll ?? 0);
    public double Opacity { get; init; } = 1;
    public FontStyle FontStyle => IsEmpty || Opacity < 1 ? FontStyles.Italic : FontStyles.Normal;
    public Brush Background { get; set; } = Brushes.Transparent;

    public string OriginLabel { get; init; } = "";
    public Brush OriginFill { get; init; } = Brushes.Transparent;
    public Brush OriginForeground { get; init; } = Brushes.Transparent;
    public Visibility OriginVisibility => OriginLabel.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public IReadOnlyList<TierDot> TierDots { get; init; } = [];
    public Visibility TierDotsVisibility => TierDots.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DetailVisibility => Detail.Length > 0 || TierDots.Count > 0 || OriginLabel.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string? TierToolTip { get; init; }

    // Green when the tier passes the threshold, yellow below it.
    public Brush TargetBrush { get; init; } = Brushes.Transparent;
    public string? TargetToolTip { get; init; }
    public Visibility TargetVisibility => TargetToolTip != null ? Visibility.Visible : Visibility.Collapsed;

    public bool IsEmpty { get; init; }
    public Visibility EmptyVisibility => IsEmpty ? Visibility.Visible : Visibility.Collapsed;
    public string? Ladder { get; init; }
    // A "Crafted" mod of the item: made by an essence, so its catalog row is the essence one.
    public bool FromEssence { get; init; }
    public System.Windows.Input.Cursor? Cursor => IsEmpty || Ladder != null ? System.Windows.Input.Cursors.Hand : null;
}

public sealed record TierDot(Brush Fill, double Size);

public sealed record CraftTierRow(string Label, string Text, double Opacity, Brush LabelBrush, FontWeight Weight);

// Tier 0 is the shared threshold.
public sealed record TierChoice(int Tier, string Label);

public sealed class CraftRow : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public string? Ladder { get; init; }

    public bool Highlighted
    {
        get => _highlighted;
        set
        {
            if (_highlighted == value)
                return;
            _highlighted = value;
            PropertyChanged?.Invoke(this, new(nameof(Highlighted)));
        }
    }
    private bool _highlighted;

    // Item-dependent values: on a new item the row is not recreated but copies them, see CopyFrom and AffixTable.ItemsSource.
    public required AffixKind Kind { get; init; }
    public required string Text { get; set; }
    // The full description (a tooltip); Note is its short form next to the text: tiers on this item level, on the item.
    public required string Detail { get; set; }
    public string Note { get; set; } = "";
    public Brush CategoryBrush { get; set; } = Brushes.Transparent;
    public string CategoryLabel { get; set; } = "";
    public string ChanceText { get; set; } = "—";
    public double ChanceSort { get; set; } = -1;
    // Relative to the most likely mod in the table.
    public double ChanceBarWidth { get; set; }
    public string WeightText { get; set; } = "?";
    public int WeightSort { get; set; }
    public double RowOpacity { get; set; } = 1;
    public IReadOnlyList<CraftTierRow> Tiers { get; set; } = [];
    public IReadOnlyList<SourceOption> SourceOptions { get; init; } = [];
    public SourceGroup Group { get; init; } = CraftLocal.Group("normal");
    // An essence row shares its ladder key with the base ladder of the same mod.
    public bool IsEssence { get; init; }
    public IReadOnlyList<SourceChip> Sources { get; set; } = [];
    // Null for non-ladder mods (essences, special desecrated mods).
    public string? LadderKey { get; init; }
    public bool IsTarget { get; set; }
    public bool CanTarget => LadderKey != null;
    // Desecration does not count for this target (its slot is for something else).
    public bool IsNormalOnly { get; set; }
    public bool IsFracture { get; set; }
    public IReadOnlyList<TierChoice> TierChoices { get; set; } = [];
    // Notifies: a tier tab (any / top 3 / top 2 / best) resets the picks of all rows.
    public int SelectedTier
    {
        get => _selectedTier;
        set
        {
            if (_selectedTier == value)
                return;
            _selectedTier = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedTier)));
        }
    }
    private int _selectedTier;
    // The target settings below: created only for target rows (a row is cheaper to draw without them).
    public Visibility TargetOptionsVisibility => IsTarget ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TierPickVisibility => IsTarget && TierChoices.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    public bool HasRange { get; set; }
    public string MinValueText { get; set; } = "";
    public Visibility MinValueVisibility => IsTarget && HasRange ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NormalOnlyVisibility =>
        IsTarget && SourceOptions.Any(o => o.Kind == SourceKind.Desecration) && SourceOptions.Any(o => o.Kind != SourceKind.Desecration)
            ? Visibility.Visible : Visibility.Collapsed;

    // Fracturing fixes a mod that orbs rolled, not an essence or a lord mod.
    public Visibility FractureVisibility =>
        IsTarget && SourceOptions.Any(o => o.Kind == SourceKind.Orbs) ? Visibility.Visible : Visibility.Collapsed;

    public string Key => $"{Group.Order}|{Kind}|{Ladder}|{LadderKey}|{string.Join(",", SourceOptions.Select(o => o.Label))}";

    public void SetTarget(bool on)
    {
        if (IsTarget == on)
            return;
        IsTarget = on;
        PropertyChanged?.Invoke(this, new(nameof(IsTarget)));
        PropertyChanged?.Invoke(this, new(nameof(TargetOptionsVisibility)));
        PropertyChanged?.Invoke(this, new(nameof(NormalOnlyVisibility)));
        PropertyChanged?.Invoke(this, new(nameof(FractureVisibility)));
        PropertyChanged?.Invoke(this, new(nameof(TierPickVisibility)));
        PropertyChanged?.Invoke(this, new(nameof(MinValueVisibility)));
    }

    public void SetFracture(bool on)
    {
        if (IsFracture == on)
            return;
        IsFracture = on;
        PropertyChanged?.Invoke(this, new(nameof(IsFracture)));
    }

    public void CopyFrom(CraftRow other)
    {
        Text = other.Text;
        Detail = other.Detail;
        Note = other.Note;
        CategoryBrush = other.CategoryBrush;
        CategoryLabel = other.CategoryLabel;
        ChanceText = other.ChanceText;
        ChanceSort = other.ChanceSort;
        ChanceBarWidth = other.ChanceBarWidth;
        WeightText = other.WeightText;
        WeightSort = other.WeightSort;
        RowOpacity = other.RowOpacity;
        Tiers = other.Tiers;
        Sources = other.Sources;
        IsTarget = other.IsTarget;
        IsNormalOnly = other.IsNormalOnly;
        IsFracture = other.IsFracture;
        TierChoices = other.TierChoices;
        SelectedTier = other.SelectedTier;
        HasRange = other.HasRange;
        MinValueText = other.MinValueText;
        PropertyChanged?.Invoke(this, new(string.Empty));
    }
}

public sealed record SourceChip(string Label, ImageSource? Icon, string Detail, Brush Foreground, Brush Fill);

public sealed record CraftStepRow(string Label, string Detail, IReadOnlyList<TextPart> Cost, string GoodText, string GoodLabel, Brush GoodBrush,
    string RiskText, double Opacity, IReadOnlyList<ImageSource> Icons, StepResult Result, bool HasTargets = false)
{
    public bool CanApply => Result.Spec != null && Result.Unavailable == null;
    public Visibility RepeatVisibility => CanApply && Result.Repeatable && HasTargets && Result.Good > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string? Warning => Result.Unavailable == null ? Result.Warning?.Text() : null;
    public Visibility WarningVisibility => Warning != null ? Visibility.Visible : Visibility.Collapsed;
    // An unavailable step is one line: its name and why.
    public string Note => Result.Unavailable != null ? Detail : "";
    public Visibility CostVisibility => Cost.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DetailVisibility => Result.Unavailable == null && Detail.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}
