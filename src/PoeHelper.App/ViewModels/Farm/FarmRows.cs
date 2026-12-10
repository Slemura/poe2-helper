using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace PoeHelper.App.ViewModels.Farm;

public sealed record FarmPartBadge(ImageSource Icon, string Caption, string Tip)
{
    public Visibility CaptionVisibility => Caption.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
}

public sealed class FarmPresetRow(FarmPreset preset) : INotifyPropertyChanged
{
    public FarmPreset Preset => preset;
    public string Name => string.IsNullOrWhiteSpace(preset.Name) ? Strings.Farm_Untitled : preset.Name;
    public IReadOnlyList<FarmPartBadge> Parts => preset.Parts.Select(p => new FarmPartBadge(FarmUi.Icon(p), FarmUi.TierCaption(p), p.Label.Text())).ToList();

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    public override string ToString() => Name;
}

public sealed class FarmPartRow(FarmPart part) : INotifyPropertyChanged
{
    public FarmPart Part => part;
    public ImageSource Icon => FarmUi.Icon(part);
    public string Label => part.Label.Text();
    public int Want => part.Rules.Count(r => r.Mode == FarmRuleMode.Want);
    public int Avoid => part.Rules.Count(r => r.Mode == FarmRuleMode.Avoid);
    public Visibility WantVisibility => Want > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AvoidVisibility => Avoid > 0 ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    public override string ToString() => $"{Label} {Want} {Avoid}";
}

public sealed record FarmBadge(string Text, Brush Fill, Brush Foreground);

public sealed record FarmGroupHeader(string Title, ImageSource? Icon, Brush Foreground)
{
    public Visibility IconVisibility => Icon != null ? Visibility.Visible : Visibility.Collapsed;
}

// Shown: the mod with the game client's lines (Russian); Mod stays English for presets and the regex.
public sealed class FarmModRow(FarmMod mod, FarmMod? shown = null, string language = "en") : INotifyPropertyChanged
{
    private FarmRuleMode? _state;

    public FarmMod Mod => mod;
    public IReadOnlyList<string> Lines { get; } = FarmUi.CombinedLines(shown ?? mod);
    // Rewards as the game names the waystone properties, in the client's language.
    public IReadOnlyList<FarmBadge> Badges { get; } = FarmUi.Badges(mod, language);
    public Visibility ExtraVisibility => Badges.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string TierTip { get; } = FarmUi.TierTip(shown ?? mod, language);
    public ImageSource? TabletIcon { get; } = mod.Tablet is { } t ? FarmUi.TabletIcon(t) : null;
    public Visibility TabletVisibility => TabletIcon != null ? Visibility.Visible : Visibility.Collapsed;
    public string TabletTip => UiText.Format(Strings.Farm_TabletOnly, mod.Tablet);

    // Both languages: the client's lines and the English ones, rewards in English and Russian.
    public string SearchText { get; } = string.Join(" ", FarmUi.CombinedLines(mod)) + " " +
                                        (shown == null ? "" : string.Join(" ", FarmUi.CombinedLines(shown)) + " ") +
                                        FarmUi.Detail(mod, "en") + " " + FarmUi.Detail(mod, "ru") + " " + mod.Tablet +
                                        (mod.Desecrated ? Strings.Farm_DesecratedSearch : "");

    public FarmRuleMode? State
    {
        get => _state;
        set
        {
            _state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        }
    }

    private int? _min;

    // First number of a wanted mod; null means any.
    public int? Min
    {
        get => _min;
        set
        {
            if (_min == value)
                return;
            _min = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MinText)));
        }
    }

    // Typed by the user: no notification, so the text under the caret is not rewritten.
    public string MinText
    {
        get => _min?.ToString() ?? "";
        set
        {
            _min = int.TryParse(value.Trim(), out var v) && v > 0 ? Math.Min(v, 999) : null;
            MinEdited?.Invoke(this);
        }
    }

    public event Action<FarmModRow>? MinEdited;
    public Visibility MinVisibility => _state == FarmRuleMode.Want && mod.Templates.Any(t => t.Contains('#')) ? Visibility.Visible : Visibility.Collapsed;

    public Brush Background => _state switch
    {
        FarmRuleMode.Want => FarmUi.WantFill,
        FarmRuleMode.Avoid => FarmUi.AvoidFill,
        _ => Brushes.Transparent,
    };

    public Brush WantBrush => _state == FarmRuleMode.Want ? CraftColors.LogAdded : FarmUi.Off;
    public Brush AvoidBrush => _state == FarmRuleMode.Avoid ? CraftColors.LogRemoved : FarmUi.Off;

    public event PropertyChangedEventHandler? PropertyChanged;
}
