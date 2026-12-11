using System.Collections.ObjectModel;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using PoeHelper.Application.Ports;

namespace PoeHelper.App.ViewModels.Farm;

public sealed partial class FarmViewModel : ObservableObject
{
    private readonly IFarmPresetStore _store;
    private readonly AppSettings _settings;
    private readonly IDesktop _desktop;
    private readonly FarmModCatalog _catalog;
    private readonly ILogger<FarmViewModel> _log;
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private FarmPreset? _preset;
    private bool _loading, _shown;

    [ObservableProperty]
    private FarmPresetRow? _selectedPreset;

    [ObservableProperty]
    private string _presetName = "";

    public FarmViewModel(IFarmPresetStore store, SettingsService settings, IDesktop desktop, FarmModCatalog catalog,
        FarmStatus status, FarmPartsViewModel parts, FarmModsViewModel mods, FarmRegexViewModel regex, ILogger<FarmViewModel> log)
    {
        (_store, _settings, _desktop, _catalog, _log) = (store, settings.Current, desktop, catalog, log);
        (Status, Parts, Mods, Regex) = (status, parts, mods, regex);
        foreach (var preset in store.Load())
            Presets.Add(new FarmPresetRow(preset));
        if (Presets.Count == 0)
            Presets.Add(new FarmPresetRow(NewPreset(Strings.Farm_DefaultPreset)));
        _saveTimer.Tick += (_, _) => Save();
        parts.Shown += OnPartShown;
        parts.Edited += OnPartEdited;
        mods.Edited += OnModsEdited;
        regex.PartReplaced += OnPartReplaced;
        regex.PresetPasted += ReceivePreset;
    }

    public ObservableCollection<FarmPresetRow> Presets { get; } = [];
    public FarmStatus Status { get; }
    public FarmPartsViewModel Parts { get; }
    public FarmModsViewModel Mods { get; }
    public FarmRegexViewModel Regex { get; }

    // Preset checked by Ctrl+Alt+C: the selected one, or the one saved in settings until the tab is opened.
    public FarmPreset? ActivePreset =>
        _preset ?? Presets.FirstOrDefault(r => r.Preset.Name == _settings.FarmPreset)?.Preset ?? Presets.FirstOrDefault()?.Preset;

    public void OnShown()
    {
        if (_shown)
            return;
        _shown = true;
        SelectedPreset = Presets.FirstOrDefault(r => r.Preset.Name == _settings.FarmPreset) ?? Presets[0];
    }

    private static FarmPreset NewPreset(string name) => new() { Name = name, Parts = [new FarmPart()] };

    partial void OnSelectedPresetChanged(FarmPresetRow? value)
    {
        if (value == null || value.Preset == _preset)
            return;
        _preset = value.Preset;
        _loading = true;
        PresetName = value.Preset.Name;
        _loading = false;
        Parts.Show(value.Preset);
        _settings.SaveFarmPreset(value.Preset.Name);
    }

    partial void OnPresetNameChanged(string value)
    {
        if (_loading || _preset == null)
            return;
        _preset.Name = value.Trim();
        PresetChanged();
    }

    // The mod list in another language: the shown part is built again.
    public void ReloadMods() => OnPartShown(Parts.Current);

    private async void OnPartShown(FarmPart? part)
    {
        Mods.Show(part);
        Regex.Show(part);
        if (part == null)
            return;
        await _catalog.EnsureAsync(part.Item);
        if (Parts.Current == part)
        {
            Mods.Refresh();
            Regex.Update();
        }
    }

    private void OnPartEdited(bool rulesChanged)
    {
        if (rulesChanged)
            Mods.Refresh();
        Regex.Update();
        PresetChanged();
    }

    private void OnModsEdited()
    {
        Regex.Update();
        PresetChanged();
    }

    private void OnPartReplaced()
    {
        PresetChanged();
        Parts.Reshow();
    }

    private void PresetChanged()
    {
        SelectedPreset?.Refresh();
        Parts.Selected?.Refresh();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        _saveTimer.Stop();
        try
        {
            _store.Save(Presets.Select(r => r.Preset));
            if (_preset != null)
                _settings.SaveFarmPreset(_preset.Name);
        }
        catch (Exception e)
        {
            _log.LogError(e, "farm-presets.json could not be saved");
            Status.Text = Strings.Farm_SaveFailed;
        }
    }

    private void Add(FarmPreset preset)
    {
        // Names stay unique: the active preset is remembered by name.
        var name = preset.Name;
        for (var i = 2; Presets.Any(r => r.Preset.Name == preset.Name); i++)
            preset.Name = $"{name} {i}";
        var row = new FarmPresetRow(preset);
        Presets.Add(row);
        SelectedPreset = row;
        Save();
    }

    [RelayCommand]
    private void AddPreset() => Add(NewPreset(Strings.Farm_NewPreset));

    [RelayCommand]
    private void DuplicatePreset()
    {
        if (_preset == null)
            return;
        var copy = _store.Clone(_preset);
        copy.Name += Strings.Farm_CopySuffix;
        Add(copy);
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset is not { } row || !_desktop.Confirm(UiText.Format(Strings.Farm_ConfirmDelete, row.Name)))
            return;
        var index = Presets.IndexOf(row);
        Presets.Remove(row);
        if (Presets.Count == 0)
            Presets.Add(new FarmPresetRow(NewPreset(Strings.Farm_NewPreset)));
        SelectedPreset = Presets[Math.Min(index, Presets.Count - 1)];
        Save();
    }

    [RelayCommand]
    private void SharePreset()
    {
        if (_preset == null)
            return;
        Status.Text = _desktop.CopyText(_store.Export(_preset))
            ? Strings.Farm_PresetCopied
            : Strings.Common_ClipboardBusy;
    }

    [RelayCommand]
    private void ReceivePreset()
    {
        if (_desktop.PastedText() is { } text && _store.Import(text) is { } preset)
        {
            Add(preset);
            Status.Text = UiText.Format(Strings.Farm_PresetAdded, preset.Name);
        }
        else
            Status.Text = UiText.Format(Strings.Farm_NoPresetInClipboard, _store.SharePrefix);
    }
}
