using System.Net.Http;
using System.Windows;
using Microsoft.Extensions.Logging;
using PoeHelper.Application.Ports;

namespace PoeHelper.App.ViewModels.Farm;

public sealed partial class FarmRegexViewModel(
    FarmModCatalog catalog, FarmStatus status, IDesktop desktop, IFarmTradeSearch trade, PriceCatalog prices,
    IFarmPresetStore presets, ILogger<FarmRegexViewModel> log) : ObservableObject
{
    private FarmPart? _part;

    [ObservableProperty]
    private string _title = Strings.Regex_Title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HintVisibility))]
    private FarmRegexResult? _result;

    [ObservableProperty]
    private string _lengthText = "";

    [ObservableProperty]
    private bool _isOverLength;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningsVisibility))]
    private string _warnings = "";

    public Visibility HintVisibility => string.IsNullOrEmpty(Result?.Text) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WarningsVisibility => Warnings.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public event Action? PartReplaced;
    public event Action? PresetPasted;

    public void Show(FarmPart? part)
    {
        _part = part;
        Update();
    }

    public void Update()
    {
        Title = _part == null ? Strings.Regex_Title : UiText.Format(Strings.Regex_TitleOf, _part.Label.Text());
        if (_part is not { } part || catalog.Get(part.Item) is not { } data)
        {
            Result = null;
            LengthText = Warnings = "";
            IsOverLength = false;
            return;
        }
        var result = data.Regex.Build(part);
        Result = result;
        LengthText = $"{result.Length} / {FarmRegex.DefaultMaxLength}";
        IsOverLength = result.Length > FarmRegex.DefaultMaxLength;
        Warnings = string.Join("\n", result.Warnings.Select(w => "• " + w.Text()));
    }

    [RelayCommand]
    private void Copy()
    {
        var text = Result?.Text ?? "";
        if (text.Length == 0)
        {
            status.Text = Strings.Regex_Empty;
            return;
        }
        status.Text = desktop.CopyText(text)
            ? Strings.Regex_Copied
            : Strings.Common_ClipboardBusy;
    }

    [RelayCommand]
    private void Import()
    {
        if (_part is not { } part || catalog.Get(part.Item) is not { } data)
            return;
        var text = desktop.PastedText()?.Trim();
        if (string.IsNullOrEmpty(text) || text.Contains('\n'))
        {
            status.Text = Strings.Regex_NoRegexInClipboard;
            return;
        }
        if (text.StartsWith(presets.SharePrefix, StringComparison.OrdinalIgnoreCase))
        {
            PresetPasted?.Invoke();
            return;
        }
        if (part.Rules.Count > 0 && !desktop.Confirm(UiText.Format(Strings.Regex_ConfirmReplace, part.Label.Text())))
            return;
        var imported = data.Regex.Import(text, out var warnings);
        part.Rules = imported.Rules;
        part.Want = imported.Want;
        part.TierMin = imported.TierMin;
        part.TierMax = imported.TierMax;
        part.Thresholds = imported.Thresholds;
        part.RawTerms = imported.RawTerms;
        if (imported.Tablet != null)
            part.Tablet = imported.Tablet;
        PartReplaced?.Invoke();
        status.Text = UiText.Format(Strings.Regex_Imported, imported.Rules.Count) +
                      (imported.RawTerms.Count > 0 ? UiText.Format(Strings.Regex_ImportedRaw, imported.RawTerms.Count) : "") +
                      (warnings.Count > 0 ? ". " + string.Join(" ", warnings.Select(w => w.Text())) : ".");
    }

    [RelayCommand]
    private async Task TradeAsync()
    {
        if (_part is not { } part || catalog.Get(part.Item) is not { } data)
            return;
        if ((prices.League("poe2") ?? prices.CurrentLeague("poe2")) is not { } league)
        {
            status.Text = Strings.Regex_NoLeague;
            return;
        }
        status.Text = UiText.Format(Strings.Regex_Searching, league);
        try
        {
            var found = await trade.LinkAsync(league, part, data.Pool);
            if (found.Url == null)
            {
                status.Text = UiText.Format(Strings.Regex_TradeUnavailable, found.Unavailable?.Text() ?? "");
                log.LogWarning("Farm trade refused: {Reason}", found.Unavailable?.Text());
                return;
            }
            desktop.OpenUrl(found.Url);
            status.Text = UiText.Format(Strings.Regex_TradeOpened, league) + (found.Warnings.Count > 0 ? " " + string.Join(" ", found.Warnings.Select(w => w.Text())) : "");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogError(e, "Farm trade link failed");
            status.Text = Strings.Regex_TradeFailed;
        }
    }
}
