namespace PoeHelper.Domain.Pricing;

// Value is in the game's small currency. Liquidity (listings or traded volume) only picks the main variant.
// Change is the 7-day change in %; LowData means few trades or listings.
public sealed record PriceEntry(
    string Name, string? BaseType, string? Variant, int? Links, int? GemLevel, int? GemQuality, bool Corrupted,
    double Value, double Liquidity, string Type, double? Change = null, bool LowData = false, string? Icon = null)
{
    public bool IsUnique => Type.StartsWith("Unique", StringComparison.Ordinal);
    public bool IsGem => Type == "SkillGem";
    public bool IsExchange => !IsUnique && !IsGem;
}

public readonly record struct NameMatch(string Name, int Distance);

// Exact lookup by normalized key, otherwise the nearest name by Levenshtein distance.
public sealed class NameSet
{
    private readonly Dictionary<string, string> _byKey = new(StringComparer.Ordinal);
    private string[] _keys = [];

    public int Count => _byKey.Count;

    public void Add(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name))
            _byKey.TryAdd(TextCompare.NameKey(name), name);
    }

    public void Freeze() => _keys = _byKey.Keys.ToArray();

    // maxCer: the allowed OCR error rate relative to the matched name length.
    // minLead: the next nearest name must be this much farther, else the text is ambiguous (OCR lost a word that tells
    // "Refined Catalyst X" from "Refined Catalyst Y") and nothing is returned.
    public NameMatch? Resolve(string text, double maxCer = 0.2, int minLead = 0)
    {
        var key = TextCompare.NameKey(text);
        if (key.Length == 0)
            return null;
        if (_byKey.TryGetValue(key, out var exact))
            return new NameMatch(exact, 0);

        string? best = null;
        var bestDistance = int.MaxValue;
        var secondDistance = int.MaxValue;
        foreach (var k in _keys)
        {
            // The length difference is a lower bound of the distance.
            if (Math.Abs(k.Length - key.Length) >= (minLead > 0 ? secondDistance : bestDistance))
                continue;
            var d = TextCompare.Levenshtein(key, k);
            if (d < bestDistance)
            {
                secondDistance = bestDistance;
                bestDistance = d;
                best = k;
            }
            else if (d < secondDistance)
                secondDistance = d;
        }
        if (minLead > 0 && secondDistance != int.MaxValue && secondDistance - bestDistance < minLead)
            return null;
        return best != null && bestDistance <= maxCer * best.Length ? new NameMatch(_byKey[best], bestDistance) : null;
    }
}

// Prices in the game's small currency (PoE 1 chaos, PoE 2 exalted), converted from poe.ninja's primary currency
// (chaos / divine) by the core rates.
public sealed class PriceIndex(NinjaGame game)
{
    private readonly Dictionary<string, List<PriceEntry>> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<PriceEntry>> _uniquesByBase = new(StringComparer.Ordinal);

    public NinjaGame Game => game;
    public NameSet UniqueNames { get; } = new();
    public NameSet UniqueBases { get; } = new();
    public NameSet GemNames { get; } = new();
    public NameSet ExchangeNames { get; } = new();

    public double DivineValue { get; private set; }

    public double PrimaryToSmall { get; private set; } = 1;

    public int EntryCount { get; private set; }

    // Currency id -> icon URL on the game CDN.
    public IReadOnlyDictionary<string, string> CurrencyIcons => _icons;

    private readonly Dictionary<string, string> _icons = new(StringComparer.Ordinal);

    public bool RatesFixed { get; private set; }

    // Fewer listings than this is low confidence, as poe.ninja marks it.
    public const int MinListings = 5;

    public IReadOnlyList<PriceEntry> ByName(string name) => _byName.TryGetValue(name, out var list) ? list : [];
    public IEnumerable<PriceEntry> Entries => _byName.Values.SelectMany(l => l);

    public IEnumerable<PriceEntry> ExchangeEntries => _byName.Values.SelectMany(l => l).Where(e => e.IsExchange);
    public IReadOnlyList<PriceEntry> UniquesByBase(string baseType) => _uniquesByBase.TryGetValue(baseType, out var list) ? list : [];

    public bool HasExchange(string name) => _byName.TryGetValue(name, out var known) && known.Any(e => e.IsExchange);

    public void AddCurrencyIcon(string id, string url) => _icons.TryAdd(id, url);

    public void FixRates(double primaryToSmall, double? divineValue)
    {
        PrimaryToSmall = primaryToSmall;
        if (divineValue is { } value)
            DivineValue = value;
        RatesFixed = true;
    }

    public void Freeze()
    {
        UniqueNames.Freeze();
        UniqueBases.Freeze();
        GemNames.Freeze();
        ExchangeNames.Freeze();
    }

    public void Add(PriceEntry entry)
    {
        EntryCount++;
        Bucket(_byName, entry.Name).Add(entry);
        if (entry.IsUnique)
        {
            UniqueNames.Add(entry.Name);
            UniqueBases.Add(entry.BaseType);
            if (entry.BaseType != null)
                Bucket(_uniquesByBase, entry.BaseType).Add(entry);
        }
        else if (entry.IsGem)
            GemNames.Add(entry.Name);
        else
            ExchangeNames.Add(entry.Name);
    }

    private static List<PriceEntry> Bucket(Dictionary<string, List<PriceEntry>> map, string key)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];
        return list;
    }
}
