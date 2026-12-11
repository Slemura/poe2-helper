namespace PoeHelper.Domain.Pricing;

// Item names in the game client's language mapped to the English names poe.ninja uses. Built from the official trade
// site's data in both languages. Exchange items (currency, fragments, essences...) and gems are one set; unique names
// and their bases are separate, as in PriceIndex.
public sealed class LocalNames(string language)
{
    private readonly Dictionary<string, string> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _uniques = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _bases = new(StringComparer.Ordinal);
    // English name key -> local name, for lists of poe.ninja entries (the prices tab).
    private readonly Dictionary<string, string> _localItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _localUniques = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _localBases = new(StringComparer.Ordinal);

    public string Language => language;
    public NameSet Items { get; } = new();
    public NameSet Uniques { get; } = new();
    public NameSet Bases { get; } = new();

    public int Count => _items.Count + _uniques.Count + _bases.Count;

    // Many local names differ only in the last word (катализатор Иш / Тул): a read nearly as close to two names
    // gives no price rather than a wrong one.
    public const int MinLead = 2;

    public void AddItem(string local, string english) => Add(Items, _items, _localItems, local, english);
    public void AddUnique(string local, string english) => Add(Uniques, _uniques, _localUniques, local, english);
    public void AddBase(string local, string english) => Add(Bases, _bases, _localBases, local, english);

    // A poe.ninja name -> its local name, exact (by name key); null when the trade data has no such name.
    public string? LocalItem(string english) => _localItems.GetValueOrDefault(TextCompare.NameKey(english));
    public string? LocalUnique(string english) => _localUniques.GetValueOrDefault(TextCompare.NameKey(english));
    public string? LocalBase(string english) => _localBases.GetValueOrDefault(TextCompare.NameKey(english));

    public void Freeze()
    {
        Items.Freeze();
        Uniques.Freeze();
        Bases.Freeze();
    }

    // The local name read from the screen (with OCR errors) -> (the local name as the game writes it, its English name).
    public (string Local, string English)? Item(string text) => Find(Items, _items, text);
    public (string Local, string English)? Unique(string text) => Find(Uniques, _uniques, text);
    public (string Local, string English)? Base(string text) => Find(Bases, _bases, text);

    private static (string, string)? Find(NameSet set, Dictionary<string, string> map, string text) =>
        set.Resolve(text, minLead: MinLead) is { } match && map.TryGetValue(match.Name, out var english) ? (match.Name, english) : null;

    private static void Add(NameSet set, Dictionary<string, string> map, Dictionary<string, string> reverse, string local, string english)
    {
        if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(english) || !map.TryAdd(local, english))
            return;
        set.Add(local);
        reverse.TryAdd(TextCompare.NameKey(english), local);
    }
}
