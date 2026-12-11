namespace PoeHelper.Application.Ports;

public interface IFarmModSource
{
    Task<FarmModPool> LoadAsync(FarmItemKind kind, CancellationToken ct = default);

    // Mod lines of a game client language ("ru") paired with the English ones.
    Task<FarmLocale> LoadLocaleAsync(FarmItemKind kind, string language, CancellationToken ct = default);
}

public interface IFarmPresetStore
{
    string SharePrefix { get; }

    List<FarmPreset> Load();

    void Save(IEnumerable<FarmPreset> presets);

    string Export(FarmPreset preset);

    FarmPreset? Import(string text);

    FarmPreset Clone(FarmPreset preset);
}

// Unavailable: the trade site refused (rate limit, maintenance) and says why.
public sealed record FarmTradeResult(string? Url, int Total, IReadOnlyList<Phrase> Warnings, Phrase? Unavailable = null);

public interface IFarmTradeSearch
{
    Task<FarmTradeResult> SearchAsync(string league, FarmPart part, FarmModPool pool, CancellationToken ct = default);
}
