using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using PoeHelper.Domain.Levelling;
using PoeHelper.Infrastructure.Levelling;

namespace PoeHelper.App.ViewModels;

public sealed partial class LevellingPageOption(ModPage page, Action changed) : ObservableObject
{
    public ModPage Page { get; } = page;
    public string Label { get; } = page.Label.Text();

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => changed();
}

public sealed record LevellingGroup(string Title, IReadOnlyList<LevellingPageOption> Pages);

public enum BaseRowState { Older, Now, Next, Later }

public sealed record LevellingBaseRow(int Level, string Name, string Zone, string Properties, BaseRowState State)
{
    public string Mark => State switch
    {
        BaseRowState.Now => Strings.Levelling_Now,
        BaseRowState.Next => Strings.Levelling_Next,
        _ => "",
    };
}

public sealed partial class LevellingSection(ModPage page) : ObservableObject
{
    public ModPage Page { get; } = page;
    public string Title { get; } = page.Label.Text();
    public IReadOnlyList<BaseItem> Bases { get; set; } = [];

    [ObservableProperty]
    private IReadOnlyList<LevellingBaseRow> _rows = [];

    [ObservableProperty]
    private string _status = Strings.Levelling_Loading;
}

// The levelling tab: base types of the chosen item classes by drop level, with the first campaign zone of that level
// and the player's current area level (Client.txt) marking what drops now and what comes next.
public sealed partial class LevellingViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly ILogger<LevellingViewModel> _log;
    private readonly CampaignZones _zones;
    private readonly List<LevellingPageOption> _options;
    private readonly LevellingNoticeController _notice;
    private readonly LevellingProgress _progress = new();
    private bool _loading;

    public LevellingViewModel(SettingsService settings, ZoneHintsController zones, LevellingNoticeController notice,
        ILogger<LevellingViewModel> log)
    {
        _settings = settings;
        _notice = notice;
        _log = log;
        _zones = CampaignZoneData.Load();
        // The saved choice is restored through IsSelected, which calls OnSelectionChanged before _options exists.
        _loading = true;
        var chosen = settings.Current.LevellingPages.ToHashSet(StringComparer.Ordinal);
        _options = ModPages.All.Where(p => p.Group is ModPageGroup.Jewellery or ModPageGroup.Armour or ModPageGroup.Weapons)
            .Select(p => new LevellingPageOption(p, OnSelectionChanged) { IsSelected = chosen.Contains(p.Id) }).ToList();
        Groups =
        [
            new(Strings.Levelling_GroupWeapons, _options.Where(o => o.Page.Group == ModPageGroup.Weapons).ToList()),
            new(Strings.Levelling_GroupArmour, _options.Where(o => o.Page.Group == ModPageGroup.Armour).ToList()),
            new(Strings.Levelling_GroupJewellery, _options.Where(o => o.Page.Group == ModPageGroup.Jewellery).ToList()),
        ];
        zones.AreaChanged += OnAreaChanged;
        if (zones.LastArea is { } area)
            OnAreaChanged(area);
        RebuildSections();
        _loading = false;
    }

    public IReadOnlyList<LevellingGroup> Groups { get; }

    public ObservableCollection<LevellingSection> Sections { get; } = [];

    public bool NothingChosen => Sections.Count == 0;

    [ObservableProperty]
    private string _areaText = Strings.Levelling_AreaUnknown;

    // Area level of the last zone entered. Towns count (their level is the act's); hideouts do not: nothing drops
    // there and their level follows the character.
    public int? AreaLevel { get; private set; }

    private void OnAreaChanged(AreaEntered area)
    {
        if (area.Level <= 0 || area.Code.StartsWith("Hideout", StringComparison.OrdinalIgnoreCase))
            return;
        AreaLevel = area.Level;
        var from = _progress.Enter(area.Level, area.Initial);
        var name = _zones.All.FirstOrDefault(z => string.Equals(z.Code, area.Code, StringComparison.OrdinalIgnoreCase))?.Name ?? area.Code;
        AreaText = UiText.Format(Strings.Levelling_Area, name, area.Level);
        foreach (var section in Sections)
            Fill(section);
        if (from is { } previous)
            Announce(previous, area.Level);
    }

    public bool Notices
    {
        get => _settings.Current.LevellingNotices;
        set
        {
            _settings.Current.SaveLevellingNotices(value);
            if (!value)
                _notice.Hide();
            OnPropertyChanged();
        }
    }

    // A new highest area level: the bases of the chosen classes that start to drop on the way there.
    private void Announce(int previousLevel, int level)
    {
        var lines = Sections.SelectMany(s => LevellingBases.StartingBetween(s.Bases, previousLevel, level)
            .Select(b => new LevellingNoticeLine(s.Title, b.Name, b.Level))).ToList();
        if (lines.Count == 0)
            return;
        _log.LogInformation("Area level {Previous} -> {Level}: new bases {Bases}", previousLevel, level,
            string.Join(", ", lines.Select(l => l.Base)));
        if (Notices)
            _notice.Show(level, lines);
    }

    private void OnSelectionChanged()
    {
        if (_loading)
            return;
        _settings.Current.SaveLevellingPages(_options.Where(o => o.IsSelected).Select(o => o.Page.Id));
        RebuildSections();
    }

    private void RebuildSections()
    {
        var chosen = _options.Where(o => o.IsSelected).Select(o => o.Page).ToList();
        foreach (var stale in Sections.Where(s => !chosen.Contains(s.Page)).ToList())
            Sections.Remove(stale);
        foreach (var page in chosen)
        {
            if (Sections.Any(s => s.Page == page))
                continue;
            var section = new LevellingSection(page);
            var index = Sections.TakeWhile(s => chosen.IndexOf(s.Page) < chosen.IndexOf(page)).Count();
            Sections.Insert(index, section);
            _ = LoadAsync(section);
        }
        OnPropertyChanged(nameof(NothingChosen));
    }

    private async Task LoadAsync(LevellingSection section)
    {
        try
        {
            section.Bases = await Task.Run(() => Poe2DbBases.LoadAsync(section.Page.Id, AppPaths.Poe2DbCache, AppPaths.Poe2DbMaxAge));
            section.Status = "";
            Fill(section);
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "Bases of {Page} could not be loaded", section.Page.Id);
            section.Status = UiText.Format(Strings.Levelling_LoadFailed, e.Message);
        }
    }

    private void Fill(LevellingSection section)
    {
        var (current, next) = AreaLevel is { } level ? LevellingBases.Around(section.Bases, level) : (null, null);
        section.Rows = section.Bases.OrderBy(b => b.Level).Select(b => new LevellingBaseRow(b.Level, b.Name, ZoneText(b.Level),
            string.Join(" · ", b.Properties),
            AreaLevel == null ? BaseRowState.Later
            : b == current ? BaseRowState.Now
            : b == next ? BaseRowState.Next
            : b.Level <= AreaLevel ? BaseRowState.Older : BaseRowState.Later)).ToList();
    }

    public bool CopyHints
    {
        get => _settings.Current.LevellingCopyHints;
        set
        {
            _settings.Current.SaveLevellingCopyHints(value);
            OnPropertyChanged();
        }
    }

    public string ZoneText(int level) =>
        _zones.FirstAt(level) is { } zone ? UiText.Format(Strings.Levelling_ZoneLevel, zone.Name, zone.Level) : Strings.Levelling_AfterCampaign;
}
