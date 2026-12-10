using PoeHelper.Application.Farming;

namespace PoeHelper.App.ViewModels.Farm;

public sealed class FarmModCatalog(FarmLibrary library, FarmStatus status)
{
    private readonly Dictionary<FarmItemKind, List<FarmModRow>> _rows = [];

    public FarmData? Get(FarmItemKind kind) => library.Get(kind);

    public IReadOnlyList<FarmModRow>? Rows(FarmItemKind kind) => _rows.GetValueOrDefault(kind);

    public Task<FarmLocale?> EnsureLocaleAsync(FarmItemKind kind, string language) => library.EnsureLocaleAsync(kind, language);

    public async Task<FarmData?> EnsureAsync(FarmItemKind kind)
    {
        if (library.Get(kind) is { } loaded)
            return loaded;
        status.Text = kind == FarmItemKind.Waystone ? Strings.Farm_LoadingWaystoneMods : Strings.Farm_LoadingTabletMods;
        var data = await library.EnsureAsync(kind);
        if (data == null)
        {
            status.Text = Strings.Farm_ModsFailed;
            return null;
        }
        if (!_rows.ContainsKey(kind))
        {
            _rows[kind] = data.Pool.Mods
                .OrderBy(m => m.Desecrated).ThenBy(m => m.Tablet.HasValue).ThenBy(m => m.Tablet)
                .Select(m => new FarmModRow(m)).ToList();
            status.Text = UiText.Format(Strings.Farm_Source, Strings.Poe2Db_FarmSource, data.Pool.FetchedAt.ToLocalTime());
        }
        return data;
    }
}
