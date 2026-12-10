using PoeHelper.Application.Farming;

namespace PoeHelper.App.ViewModels.Farm;

public sealed class FarmModCatalog(FarmLibrary library, FarmStatus status, SettingsService settings)
{
    // Rows with the lines of the game language they were built for: another language rebuilds them.
    private readonly Dictionary<FarmItemKind, (string Language, List<FarmModRow> Rows)> _rows = [];

    // The game client's language: the setting, or Russian once a Russian waystone or tablet has been copied (as the
    // craft tab does).
    public string Language => settings.Current.GameLanguage == "en" && CopiedLanguage is { } copied ? copied : settings.Current.GameLanguage;

    public string? CopiedLanguage { get; set; }

    public FarmData? Get(FarmItemKind kind) => library.Get(kind);

    public IReadOnlyList<FarmModRow>? Rows(FarmItemKind kind) =>
        _rows.TryGetValue(kind, out var built) && built.Language == Language ? built.Rows : null;

    public Task<FarmLocale?> EnsureLocaleAsync(FarmItemKind kind, string language) => library.EnsureLocaleAsync(kind, language);

    public async Task<FarmData?> EnsureAsync(FarmItemKind kind)
    {
        if (library.Get(kind) is { } loaded && Rows(kind) != null)
            return loaded;
        status.Text = kind == FarmItemKind.Waystone ? Strings.Farm_LoadingWaystoneMods : Strings.Farm_LoadingTabletMods;
        var data = await library.EnsureAsync(kind);
        if (data == null)
        {
            status.Text = Strings.Farm_ModsFailed;
            return null;
        }
        if (Rows(kind) == null)
        {
            // The Russian client: lines from poe2db's Russian page; English if it cannot be loaded.
            var language = Language;
            var locale = language == "en" ? null : await library.EnsureLocaleAsync(kind, language);
            _rows[kind] = (language, data.Pool.Mods
                .OrderBy(m => m.Desecrated).ThenBy(m => m.Tablet.HasValue).ThenBy(m => m.Tablet)
                .Select(m => new FarmModRow(m, locale?.Localize(m))).ToList());
            status.Text = UiText.Format(Strings.Farm_Source, Strings.Poe2Db_FarmSource, data.Pool.FetchedAt.ToLocalTime());
        }
        return data;
    }
}
