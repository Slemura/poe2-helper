namespace PoeHelper.Application.Ports;

// Item names in the game client's language, for a client that is not in English.
public interface ILocalNamesSource
{
    Task<LocalNames> LoadAsync(NinjaGame game, string language, CancellationToken ct);
}
