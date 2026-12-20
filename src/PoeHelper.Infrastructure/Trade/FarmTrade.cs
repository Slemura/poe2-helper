using System.Text.Json.Nodes;

namespace PoeHelper.Infrastructure.Trade;

public sealed record FarmTradeQuery(JsonObject Query, IReadOnlyList<Phrase> Warnings);

// PoE 2 trade search for part of a farm preset: waystone/tablet category, tablet base, tiers and property thresholds
// (map_filters), wanted mods as an "and" / "count" group, banned ones as a "not" group. Explicit stats also find
// desecrated mods (checked 2026-12-06). The link carries the query itself (?q=, as Exiled Exchange 2 does), so it costs
// no API search: those are limited, and going over the limit closes the trade for up to 30 minutes.
// Instant Buyout only; tablets must be whole (>= 10 uses).
public sealed class FarmTrade(FarmModPool pool, TradeStats stats)
{
    private static readonly Dictionary<FarmRewardKind, string> PropertyFilters = new Dictionary<FarmRewardKind, string>
    {
        [FarmRewardKind.WaystoneChance] = "map_bonus",
        [FarmRewardKind.ItemRarity] = "map_iir",
        [FarmRewardKind.PackSize] = "map_packsize",
        [FarmRewardKind.MonsterRarity] = "map_rare_monsters",
        [FarmRewardKind.Effectiveness] = "map_magic_monsters",
    };

    private readonly Dictionary<string, string?> _statOf = new(StringComparer.OrdinalIgnoreCase);

    public static string SearchUrl(string league, string id) =>
        $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(league)}/{id}";

    // Only what a URL needs is escaped: a preset with many mods makes a long link.
    public static string QueryUrl(string league, JsonObject query) =>
        $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(league)}?q=" +
        Uri.EscapeDataString(query.ToJsonString())
            .Replace("%7B", "{").Replace("%7D", "}").Replace("%5B", "[").Replace("%5D", "]").Replace("%3A", ":").Replace("%2C", ",");

    // The trade stat least likely to match other mods of the pool; null when the mod is not on trade.
    public string? StatOf(FarmMod mod)
    {
        if (_statOf.TryGetValue(mod.Key, out var cached))
            return cached;
        var candidates = Candidates(mod).ToList();
        var best = candidates.Count == 0
            ? null
            : candidates.MinBy(id => pool.Mods.Count(m => m.Item == mod.Item && Candidates(m).Contains(id)));
        return _statOf[mod.Key] = best;
    }

    // More than one means the search also matches other mods.
    public int Shared(FarmMod mod) =>
        StatOf(mod) is { } id ? pool.Mods.Count(m => m.Item == mod.Item && StatOf(m) == id) : 0;

    private IEnumerable<string> Candidates(FarmMod mod)
    {
        // A multi-line trade stat ("...\nBreaches remain open...") is matched whole, otherwise line by line.
        if (mod.Templates.Count > 1 && stats.FindId("explicit", string.Join("\n", mod.Templates)) is { } whole)
            yield return whole;
        foreach (var t in mod.Templates)
            if (stats.FindId("explicit", t) is { } id)
                yield return id;
    }

    public const int TabletUses = 10;

    public const string UsesRemainingStat = "pseudo.pseudo_number_of_uses_remaining";

    public FarmTradeQuery Build(FarmPart part)
    {
        var warnings = new List<Phrase>();
        var query = new JsonObject { ["status"] = new JsonObject { ["option"] = "securable" } };
        if (part.Item == FarmItemKind.Tablet && part.Tablet is { } tablet)
            query["type"] = $"{tablet} Tablet";

        var mapFilters = new JsonObject();
        if (part.Item == FarmItemKind.Waystone)
        {
            if (!part.AnyTier)
            {
                var tier = new JsonObject();
                if (part.TierMin > 1)
                    tier["min"] = part.TierMin;
                if (part.TierMax is > 0 and < 16)
                    tier["max"] = part.TierMax;
                mapFilters["map_tier"] = tier;
            }
            foreach (var (kind, value) in part.Thresholds.OrderBy(t => t.Key))
                if (value > 0 && PropertyFilters.TryGetValue(kind, out var filter))
                    mapFilters[filter] = new JsonObject { ["min"] = value };
        }
        var filters = new JsonObject
        {
            ["type_filters"] = new JsonObject
            {
                ["filters"] = new JsonObject
                {
                    ["category"] = new JsonObject { ["option"] = part.Item == FarmItemKind.Tablet ? "map.tablet" : "map.waystone" },
                },
            },
        };
        if (mapFilters.Count > 0)
            filters["map_filters"] = new JsonObject { ["filters"] = mapFilters };
        query["filters"] = filters;

        var groups = new JsonArray();
        if (part.Item == FarmItemKind.Tablet)
            groups.Add(new JsonObject
            {
                ["type"] = "and",
                ["filters"] = new JsonArray(new JsonObject { ["id"] = UsesRemainingStat, ["value"] = new JsonObject { ["min"] = TabletUses } }),
            });
        var want = Stats(part, FarmRuleMode.Want, warnings);
        if (want.Count > 0)
        {
            var group = new JsonObject();
            if (part.Want == FarmWant.All)
                group["type"] = "and";
            else
            {
                var min = part.Want == FarmWant.AtLeast ? Math.Min(part.WantCount, want.Count) : 1;
                group["type"] = "count";
                group["value"] = new JsonObject { ["min"] = min };
            }
            group["filters"] = Filters(want);
            groups.Add(group);
        }
        var avoid = Stats(part, FarmRuleMode.Avoid, warnings);
        if (avoid.Count > 0)
            groups.Add(new JsonObject { ["type"] = "not", ["filters"] = Filters(avoid) });
        if (groups.Count > 0)
            query["stats"] = groups;
        if (part.RawTerms.Count > 0)
            warnings.Add(Phrase.Of(PhraseKey.TradeRawTerms, string.Join(" ", part.RawTerms)));

        return new FarmTradeQuery(new JsonObject { ["query"] = query, ["sort"] = new JsonObject { ["price"] = "asc" } }, warnings);
    }

    private List<(string Id, int? Min)> Stats(FarmPart part, FarmRuleMode mode, List<Phrase> warnings)
    {
        var ids = new List<(string Id, int? Min)>();
        foreach (var key in part.Keys(mode))
        {
            var mod = pool.Mods.FirstOrDefault(m => m.Item == part.Item && string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
            if (mod == null)
            {
                warnings.Add(Phrase.Of(PhraseKey.TradeModMissing, key));
                continue;
            }
            if (StatOf(mod) is not { } id)
            {
                warnings.Add(Phrase.Of(PhraseKey.TradeNotSearchable, mod.Text));
                continue;
            }
            if (Shared(mod) > 1)
                warnings.Add(Phrase.Of(PhraseKey.TradeAmbiguous, mod.Text));
            var min = mode == FarmRuleMode.Want ? part.MinOf(key) : null;
            if (min != null && mod.Templates.Sum(t => t.Count(c => c == '#')) > 1)
                warnings.Add(Phrase.Of(PhraseKey.TradeFirstNumber, mod.Text, min));
            if (ids.All(x => x.Id != id))
                ids.Add((id, min));
        }
        return ids;
    }

    private static JsonArray Filters(IEnumerable<(string Id, int? Min)> ids) =>
        new(ids.Select(x => (JsonNode)(x.Min is { } min
            ? new JsonObject { ["id"] = x.Id, ["value"] = new JsonObject { ["min"] = min } }
            : new JsonObject { ["id"] = x.Id })).ToArray());
}
