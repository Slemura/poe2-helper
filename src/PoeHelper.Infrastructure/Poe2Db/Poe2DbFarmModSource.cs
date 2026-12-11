using PoeHelper.Application.Ports;

namespace PoeHelper.Infrastructure.Poe2Db;

public sealed class Poe2DbFarmModSource(string cacheDir, TimeSpan maxAge) : IFarmModSource
{
    public Task<FarmModPool> LoadAsync(FarmItemKind kind, CancellationToken ct = default) =>
        Poe2DbFarmMods.LoadAsync(kind, cacheDir, maxAge, ct);

    public Task<FarmLocale> LoadLocaleAsync(FarmItemKind kind, string language, CancellationToken ct = default) =>
        Poe2DbFarmMods.LoadLocaleAsync(kind, language, cacheDir, maxAge, ct);
}
