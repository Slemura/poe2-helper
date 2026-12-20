using System.Text.Json.Nodes;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Farming;

public class FarmTradeLinkTests
{
    private const string League = "Conquerors of Wraeclast";

    [Fact]
    public void LinkCarriesTheWholeQuery()
    {
        var query = Query(3);

        var url = FarmTrade.QueryUrl(League, query);

        Assert.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Conquerors%20of%20Wraeclast?q=", url, StringComparison.Ordinal);
        Assert.DoesNotContain('"', url);
        Assert.DoesNotContain(' ', url);
        Assert.True(Uri.TryCreate(url, UriKind.Absolute, out var uri));
        Assert.True(JsonNode.DeepEquals(query, JsonNode.Parse(Uri.UnescapeDataString(uri.Query["?q=".Length..]))));
    }

    // Windows refuses links over 2083 characters.
    [Fact]
    public void TwentyModsFitInALink() => Assert.InRange(FarmTrade.QueryUrl(League, Query(20)).Length, 1, 2000);

    private static JsonObject Query(int mods)
    {
        var pool = TestData.FarmPool(FarmItemKind.Waystone);
        var trade = new FarmTrade(pool, TestData.Poe2TradeStats);
        var rules = pool.Mods.DistinctBy(trade.StatOf).Where(m => trade.StatOf(m) != null).Take(mods)
            .Select((m, i) => new FarmRule(m.Key, i % 2 == 0 ? FarmRuleMode.Want : FarmRuleMode.Avoid, i == 0 ? 10 : null)).ToList();
        Assert.Equal(mods, rules.Count);
        return trade.Build(new FarmPart { Item = FarmItemKind.Waystone, Rules = rules }).Query;
    }
}
