using PoeHelper.Application.Ports;

namespace PoeHelper.Application.Pricing;

public enum PriceStatusKind { Starting, SwitchingLeague, Fresh, FromCache, Unavailable }

public sealed record PriceStatus(PriceStatusKind Kind, int Entries = 0, double DivineValue = 0, string SmallSymbol = "",
    DateTime UpdatedAt = default, bool RefreshFailed = false);

// poe.ninja prices for both games, refreshed every 30 minutes (disk cache per league) and on demand; queries go to the
// in-memory index. The league is the one chosen by the user or the current temporary softcore league, re-checked on every
// refresh so a new league is picked up without a restart. On network errors the last cache is used.
public sealed class PriceCatalog : IDisposable
{
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RetryEvery = TimeSpan.FromMinutes(1);

    private readonly IPriceSource _source;
    private readonly ILocalNamesSource? _names;
    private readonly ILeagueSettings _settings;
    private readonly IClock _clock;
    private readonly ILogger<PriceCatalog> _log;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, GameState> _games = NinjaGame.All.ToDictionary(g => g.Id, g => new GameState(g));

    public PriceCatalog(IPriceSource source, ILeagueSettings settings, IClock clock, ILogger<PriceCatalog> log,
        ILocalNamesSource? names = null)
    {
        _source = source;
        _names = names;
        _settings = settings;
        _clock = clock;
        _log = log;
    }

    public event Action? Changed;

    public PriceQuery? Query(string game) => _games.TryGetValue(game, out var s) ? s.Query : null;
    public string? League(string game) => _games.TryGetValue(game, out var s) ? s.League : null;
    public string? ChosenLeague(string game) => _games[game].Choice;
    public string? CurrentLeague(string game) => _games[game].Current;
    public IReadOnlyList<string> Leagues(string game) => _games[game].Leagues;
    public bool IsLoading(string game) => _games[game].Loading;
    public PriceStatus Status(string game) => _games[game].Status;

    // The game client's language: "en", or a language whose item names are loaded from the trade site ("ru").
    // Set before Start; SetLanguage changes it later.
    public string Language { get; set; } = "en";

    public void SetLanguage(string language)
    {
        if (Language == language)
            return;
        Language = language;
        _log.LogInformation("Client language is {Language}", language);
        foreach (var state in _games.Values)
            state.WakeUp(force: false);
    }

    public void Start()
    {
        var chosen = _settings.ChosenLeagues();
        foreach (var state in _games.Values)
        {
            state.Choice = chosen.GetValueOrDefault(state.Game.Id);
            if (state.Choice != null)
                _log.LogInformation("{Game}: league from settings.json is {League}", state.Game.Title, state.Choice);
            _ = RunAsync(state, _cts.Token);
        }
    }

    // null: automatic (the current league). Saved and reloaded at once.
    public void SetLeague(string game, string? league)
    {
        var state = _games[game];
        if (state.Choice == league)
            return;
        state.Choice = league;
        _settings.SaveLeague(game, league);
        _log.LogInformation("{Game}: league is {League}", state.Game.Title, league ?? "auto (current)");
        state.WakeUp(force: false);
    }

    public void RefreshNow()
    {
        foreach (var state in _games.Values)
            state.WakeUp(force: true);
    }

    public void Dispose() => _cts.Cancel();

    private async Task RunAsync(GameState state, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await LoadAsync(state, ct);
            try
            {
                await Task.WhenAny(Task.Delay(state.Query == null ? RetryEvery : RefreshEvery, ct), state.Wake.Task);
            }
            catch (TaskCanceledException)
            {
                return;
            }
            if (state.Wake.Task.IsCompleted)
                state.Wake = GameState.NewWake();
        }
    }

    private async Task LoadAsync(GameState state, CancellationToken ct)
    {
        var game = state.Game;
        var force = state.Force;
        state.Force = false;
        var choice = state.Choice;
        state.Loading = true;
        Changed?.Invoke();
        try
        {
            await RefreshLeaguesAsync(state, choice, ct);
            var league = choice ?? state.Current ?? throw new InvalidOperationException("The current league is unknown");
            if (league != state.League)
            {
                // Prices of another league must not be shown while the new one loads.
                state.League = league;
                state.Query = null;
                state.Status = new PriceStatus(PriceStatusKind.SwitchingLeague);
                Changed?.Invoke();
            }
            await LoadNamesAsync(state, ct);
            var loaded = await _source.LoadAsync(game, league, force ? TimeSpan.Zero : RefreshEvery, offline: false, ct);
            if (state.Choice == choice)
                Publish(state, loaded, PriceStatusKind.Fresh);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            _log.LogError(e, "poe.ninja ({Game}) is unavailable", game.Title);
            await FallBackToCacheAsync(state, choice, ct);
        }
        finally
        {
            state.Loading = false;
            Changed?.Invoke();
        }
    }

    // Without local names hover prices stay English only; a failure must not stop the prices.
    private async Task LoadNamesAsync(GameState state, CancellationToken ct)
    {
        var language = Language;
        if (language == "en" || _names == null)
        {
            state.Names = null;
            return;
        }
        if (state.Names?.Language == language)
            return;
        try
        {
            state.Names = await _names.LoadAsync(state.Game, language, ct);
            _log.LogInformation("{Game}: {Count} item names in {Language}", state.Game.Title, state.Names.Count, language);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            state.Names = null;
            _log.LogError(e, "{Game}: item names in {Language} are unavailable", state.Game.Title, language);
        }
    }

    private async Task RefreshLeaguesAsync(GameState state, string? choice, CancellationToken ct)
    {
        try
        {
            state.Leagues = await _source.LeaguesAsync(state.Game, ct);
            state.Current = _source.CurrentLeague(state.Leagues) ?? state.Current;
        }
        catch (Exception e) when (!ct.IsCancellationRequested && (choice ?? state.Current) != null)
        {
            _log.LogError(e, "poe.ninja ({Game}): league list is unavailable", state.Game.Title);
        }
    }

    private async Task FallBackToCacheAsync(GameState state, string? choice, CancellationToken ct)
    {
        if (state.Query == null && state.League != null && state.Choice == choice)
        {
            var cached = await _source.LoadAsync(state.Game, state.League, RefreshEvery, offline: true, ct);
            if (cached.Index.EntryCount > 0)
                Publish(state, cached, PriceStatusKind.FromCache);
        }
        if (state.Query == null)
            state.Status = new PriceStatus(PriceStatusKind.Unavailable);
        else if (state.Status.Kind != PriceStatusKind.FromCache)
            state.Status = state.Status with { RefreshFailed = true };
    }

    private void Publish(GameState state, LoadedPrices loaded, PriceStatusKind kind)
    {
        var index = loaded.Index;
        state.Query = new PriceQuery(index, state.Names);
        state.Status = new PriceStatus(kind, index.EntryCount, index.DivineValue, state.Game.SmallSymbol, _clock.Now);
        if (kind == PriceStatusKind.Fresh)
            _log.LogInformation("Prices: {Info}; updated at {Time:HH:mm}", loaded.Info, state.Status.UpdatedAt);
        else
            _log.LogInformation("Prices: {Info}; from cache, poe.ninja is unavailable", loaded.Info);
        Changed?.Invoke();
    }

    private sealed class GameState(NinjaGame game)
    {
        public NinjaGame Game => game;
        public volatile PriceQuery? Query;
        public LocalNames? Names;
        public PriceStatus Status = new(PriceStatusKind.Starting);
        public volatile string? League;
        public string? Choice;
        public string? Current;
        public IReadOnlyList<string> Leagues = [];
        public bool Loading;
        public bool Force;
        public TaskCompletionSource Wake = NewWake();

        public static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void WakeUp(bool force)
        {
            if (force)
                Force = true;
            Wake.TrySetResult();
        }
    }
}
