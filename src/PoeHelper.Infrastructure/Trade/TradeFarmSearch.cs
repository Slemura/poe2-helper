using PoeHelper.Application.Ports;

namespace PoeHelper.Infrastructure.Trade;

public sealed class TradeFarmSearch(string cacheDir) : IFarmTradeSearch
{
    // Windows does not open links longer than 2083 characters; such a query is stored on the trade site and opened by its id.
    private const int MaxUrl = 2000;

    private readonly Dictionary<FarmItemKind, FarmTrade> _trades = [];
    private TradeClient? _client;

    public async Task<FarmTradeResult> LinkAsync(string league, FarmPart part, FarmModPool pool, CancellationToken ct = default)
    {
        try
        {
            _client ??= new TradeClient(NinjaGame.Poe2, cacheDir);
            if (!_trades.TryGetValue(part.Item, out var trade))
                _trades[part.Item] = trade = new FarmTrade(pool, await _client.StatsAsync(ct));
            var query = trade.Build(part);
            var url = FarmTrade.QueryUrl(league, query.Query);
            if (url.Length <= MaxUrl)
                return new FarmTradeResult(url, query.Warnings);
            var search = await _client.SearchAsync(league, query.Query, ct);
            return new FarmTradeResult(FarmTrade.SearchUrl(league, search.Id), query.Warnings);
        }
        catch (TradeUnavailableException e)
        {
            return new FarmTradeResult(null, [], e.Reason);
        }
    }
}
