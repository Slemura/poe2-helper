using PoeHelper.Application.Ports;

namespace PoeHelper.Application.Farming;

public sealed record FarmData(FarmModPool Pool, FarmRegex Regex);

// poe2db mods of waystones and tablets, loaded once per kind (the source keeps a disk cache).
public sealed class FarmLibrary(IFarmModSource source, ILogger<FarmLibrary> log)
{
    private readonly Dictionary<FarmItemKind, FarmData> _data = [];
    private readonly Dictionary<(FarmItemKind, string), FarmLocale> _locales = [];

    public FarmData? Get(FarmItemKind kind) => _data.GetValueOrDefault(kind);

    public FarmModPool? Pool(FarmItemKind kind) => Get(kind)?.Pool;

    // Null when the mods could not be loaded.
    public async Task<FarmData?> EnsureAsync(FarmItemKind kind)
    {
        if (Get(kind) is { } loaded)
            return loaded;
        try
        {
            var data = await Task.Run(async () =>
            {
                var pool = await source.LoadAsync(kind);
                return new FarmData(pool, new FarmRegex(pool));
            });
            return _data.TryAdd(kind, data) ? data : _data[kind];
        }
        catch (Exception e)
        {
            log.LogError(e, "Farm mods for {Kind} could not be loaded", kind);
            return null;
        }
    }

    public FarmLocale? Locale(FarmItemKind kind, string language) => _locales.GetValueOrDefault((kind, language));

    // Null when the pages could not be loaded.
    public async Task<FarmLocale?> EnsureLocaleAsync(FarmItemKind kind, string language)
    {
        if (Locale(kind, language) is { } loaded)
            return loaded;
        try
        {
            var locale = await Task.Run(() => source.LoadLocaleAsync(kind, language));
            log.LogInformation("Farm mods for {Kind} in '{Language}': {Count} lines", kind, language, locale.Count);
            return _locales.TryAdd((kind, language), locale) ? locale : _locales[(kind, language)];
        }
        catch (Exception e)
        {
            log.LogError(e, "Farm mods for {Kind} in '{Language}' could not be loaded", kind, language);
            return null;
        }
    }
}
