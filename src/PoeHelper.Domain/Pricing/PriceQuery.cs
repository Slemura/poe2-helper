using System.Globalization;

namespace PoeHelper.Domain.Pricing;

// Price: one value; Range: several variants (Value is the most liquid); NoPrice: rare, magic and normal items
// have no price by name; NotFound: the name is not in the index.
public sealed record PriceAnswer(string Kind, Phrase Name, double? Value, double? Min, double? Max, Phrase? Note)
{
    // The 7-day change in % of the main variant.
    public double? Change { get; init; }

    public bool LowData { get; init; }

    public static PriceAnswer NoPrice(Phrase note) => new("NoPrice", "", null, null, null, note);
    public static PriceAnswer NotFound(Phrase text) => new("NotFound", text, null, null, null, null);
}

// Unit is a poe.ninja currency id, drawn as an icon.
public sealed record MoneyPart(string Amount, string Unit, string Symbol);

// Sets the plate size and color.
public enum PriceTier
{
    None,
    // Below 2% of a div: small and grey.
    Cheap,
    Normal,
    // From 1 div: large with an orange border.
    Valuable,
}

// Trend is shown when |change| >= PriceQuery.MinTrend and the data is sufficient.
public sealed record PriceView(IReadOnlyList<MoneyPart> Parts, string Detail, PriceTier Tier)
{
    public double? Trend { get; init; }
    public bool LowData { get; init; }
}

// Prices by the header (hover, OCR) or by the full item text (Ctrl+Alt+C).
// names: the client is not in English; hover headers are translated to the English names of poe.ninja first.
public sealed class PriceQuery(PriceIndex index, LocalNames? names = null)
{
    public PriceIndex Index => index;

    public LocalNames? Names => names;

    // Hover only sees the header lines and the text color (rarity).
    public PriceAnswer Passive(string rarity, IReadOnlyList<string> header)
    {
        if (names == null || header.Count == 0)
            return PassiveEnglish(rarity, header);
        // The plate shows the name as the client writes it.
        if (rarity == "Unique")
        {
            if (header.Count >= 2 && names.Unique(header[0]) is { } unique)
            {
                var baseType = names.Base(header[1])?.English ?? header[1];
                return Localized(PassiveEnglish(rarity, [unique.English, baseType]), unique);
            }
            return names.Base(header[0]) is { } unidentified ? PassiveEnglish(rarity, [unidentified.English]) : PassiveEnglish(rarity, header);
        }
        // OCR may split a one-line name: then the lines together are the name.
        if (rarity is "Rare" or "Magic" or "Normal" ||
            (names.Item(header[0]) ?? (header.Count > 1 ? names.Item(string.Join(" ", header)) : null)) is not { } item)
            return PassiveEnglish(rarity, header);
        return Localized(PassiveEnglish(rarity, [item.English, .. header.Skip(1)]), item);
    }

    private static PriceAnswer Localized(PriceAnswer answer, (string Local, string English) name) =>
        answer.Name.Literal is { } english && TextCompare.Normalize(english) == TextCompare.Normalize(name.English)
            ? answer with { Name = name.Local }
            : answer;

    private PriceAnswer PassiveEnglish(string rarity, IReadOnlyList<string> header)
    {
        if (header.Count == 0)
            return PriceAnswer.NotFound("");
        return rarity switch
        {
            "Rare" => PriceAnswer.NoPrice(Phrase.Of(PhraseKey.RareNoPrice)),
            "Magic" or "Normal" => PriceAnswer.NoPrice(Phrase.Of(PhraseKey.NoPrice)),
            "Unique" when header.Count >= 2 => Unique(header[0], header[1], links: null),
            "Unique" => UniqueByBase(header[0]),
            "Gem" when IsPoe2CutGem(header[0], exact: false) => PriceAnswer.NoPrice(Phrase.Of(PhraseKey.CutGemHint)),
            "Gem" => GemAnyVariant(header[0]),
            _ => Exchange(header[0], stack: 1),
        };
    }

    // The full text gives links, gem level and quality, corruption and stack size.
    // A copy from a non-English client: the names are translated, the plate shows them as the client writes them.
    public PriceAnswer Active(ClipboardItem item)
    {
        if (names == null || item.Header.Length == 0 || item.Rarity is "Rare" or "Magic" or "Normal")
            return ActiveEnglish(item);
        if (item.Rarity == "Unique")
        {
            if (!item.Unidentified && item.Header.Length >= 2 && names.Unique(item.Header[0]) is { } unique)
            {
                var baseType = names.Base(item.Header[1])?.English ?? item.Header[1];
                return Localized(ActiveEnglish(item with { Header = [unique.English, baseType] }), unique);
            }
            return names.Base(item.Header[^1]) is { } unidentified
                ? ActiveEnglish(item with { Header = [unidentified.English] })
                : ActiveEnglish(item);
        }
        if (names.Item(item.Header[0]) is not { } local)
            return ActiveEnglish(item);
        var answer = ActiveEnglish(item with { Header = [local.English, .. item.Header.Skip(1)] });
        // A stack: "Chaos Orb ×20".
        return answer.Name.Literal is { } title && title.StartsWith(local.English + " ×", StringComparison.Ordinal)
            ? answer with { Name = local.Local + title[local.English.Length..] }
            : Localized(answer, local);
    }

    private PriceAnswer ActiveEnglish(ClipboardItem item)
    {
        if (item.Header.Length == 0)
            return PriceAnswer.NotFound("");
        return item.Rarity switch
        {
            "Rare" => PriceAnswer.NoPrice(Phrase.Of(PhraseKey.RareNoPrice)),
            "Magic" or "Normal" => PriceAnswer.NoPrice(Phrase.Of(PhraseKey.NoPrice)),
            "Unique" when item.Unidentified || item.Header.Length < 2 => UniqueByBase(item.Header[^1]),
            "Unique" => Unique(item.Header[0], item.Header[1], item.Links),
            "Gem" when IsPoe2CutGem(item.Header[0], exact: true) => UncutEquivalent(item),
            "Gem" => Gem(item.Header[0], item.GemLevel ?? 1, item.Quality, item.Corrupted),
            _ => Exchange(item.Header[0], item.StackSize),
        };
    }

    // From 1 div in divine, otherwise in the small currency (c / ex).
    public string Money(double value) => MoneyParts(value) is var p ? $"{p.Amount} {p.Symbol}" : "";

    public MoneyPart MoneyParts(double value)
    {
        var inv = CultureInfo.InvariantCulture;
        if (index.DivineValue > 0 && value >= index.DivineValue)
        {
            var divines = value / index.DivineValue;
            var divineFormat = divines >= 100 ? "0" : divines >= 10 ? "0.#" : "0.0#";
            return new MoneyPart(divines.ToString(divineFormat, inv), "divine", "div");
        }
        var format = value < 0.1 ? "0.###" : value < 10 ? "0.##" : "0";
        return new MoneyPart(value.ToString(format, inv), index.Game.SmallUnit, index.Game.SmallSymbol);
    }

    // PoE 1 ≈ 4 c, PoE 2 ≈ 8 ex.
    public const double CheapShareOfDivine = 0.02;

    public PriceTier Tier(double value) =>
        index.DivineValue <= 0 ? PriceTier.Normal
        : value >= index.DivineValue ? PriceTier.Valuable
        : value < index.DivineValue * CheapShareOfDivine ? PriceTier.Cheap
        : PriceTier.Normal;

    // Smaller changes are normal fluctuation.
    public const double MinTrend = 10;

    public static double? ShownTrend(PriceAnswer a) => !a.LowData && a.Change is { } c && Math.Abs(c) >= MinTrend ? c : null;

    // links: null when links are not visible (hover): take variants without 5L/6L and show 6L separately.
    private PriceAnswer Unique(string nameText, string baseText, int? links)
    {
        if (index.UniqueNames.Resolve(nameText) is not { } name)
            return PriceAnswer.NotFound(nameText);
        var entries = index.ByName(name.Name).Where(e => e.IsUnique).ToList();
        if (index.UniqueBases.Resolve(baseText) is { } baseMatch)
        {
            var sameBase = entries.Where(e => e.BaseType == baseMatch.Name).ToList();
            if (sameBase.Count > 0)
                entries = sameBase;
        }

        var unlinked = entries.Where(e => (e.Links ?? 0) < 5).ToList();
        var pool = links is >= 5 ? entries.Where(e => e.Links == links).ToList() : unlinked;
        if (pool.Count == 0)
            pool = entries;

        Phrase? note = null;
        if (links == null && entries.Where(e => e.Links >= 5).MaxBy(e => e.Links) is { } linked)
            note = Phrase.Of(PhraseKey.LinkedPrice, linked.Links!.Value, Money(linked.Value));
        return Summarize(name.Name, pool, note);
    }

    // An unidentified unique: only the base is known, so show all uniques on it.
    private PriceAnswer UniqueByBase(string baseText)
    {
        if (index.UniqueBases.Resolve(baseText) is not { } baseMatch)
            return PriceAnswer.NotFound(baseText);
        var perName = index.UniquesByBase(baseMatch.Name)
            .Where(e => (e.Links ?? 0) < 5)
            .GroupBy(e => e.Name)
            .Select(g => g.MaxBy(e => e.Liquidity)!)
            .ToList();
        if (perName.Count == 1)
            return Summarize(Phrase.Of(PhraseKey.UnidentifiedUnique, perName[0].Name), perName, null);
        var names = string.Join(", ", perName.OrderByDescending(e => e.Value).Take(3).Select(e => $"{e.Name} {Money(e.Value)}"));
        return Summarize(Phrase.Of(PhraseKey.UnidentifiedUnique, baseMatch.Name), perName, Phrase.Of(PhraseKey.UniquesOnBase, perName.Count, names));
    }

    private PriceAnswer GemAnyVariant(string nameText)
    {
        if (index.GemNames.Resolve(nameText) is not { } name)
            return Exchange(nameText, stack: 1);
        var pool = index.ByName(name.Name).Where(e => e.IsGem && !e.Corrupted).ToList();
        return Summarize(name.Name, pool, Phrase.Of(PhraseKey.GemVariantHint));
    }

    // poe.ninja gem variants: level, quality 20/23 or none, corruption. The exact variant, else the same level, else the nearest.
    private PriceAnswer Gem(string nameText, int level, int quality, bool corrupted)
    {
        // PoE 2 line support gems and uncut gems are exchange items.
        if (index.GemNames.Resolve(nameText) is not { } name)
            return Exchange(nameText, stack: 1);
        int? qualityBucket = quality >= 23 ? 23 : quality >= 20 ? 20 : null;
        var all = index.ByName(name.Name).Where(e => e.IsGem).ToList();
        var sameCorruption = all.Where(e => e.Corrupted == corrupted).ToList();
        var exact = sameCorruption.Where(e => e.GemLevel == level && e.GemQuality == qualityBucket).ToList();
        var label = $"{name.Name} {level}/{quality}{(corrupted ? " corr" : "")}";
        if (exact.Count > 0)
            return Summarize(label, exact, null);
        var sameLevel = sameCorruption.Where(e => e.GemLevel == level).ToList();
        // Gems without quality variants (Exceptional: Empower, Enlighten...) ignore quality.
        if (sameLevel.Count > 0)
            return Summarize(label, sameLevel, sameLevel.All(e => e.GemQuality == null) ? null : Phrase.Of(PhraseKey.QualityMismatch));
        var nearest = sameCorruption.Concat(all).MinBy(e => Math.Abs((e.GemLevel ?? 1) - level));
        return nearest == null ? PriceAnswer.NotFound(nameText) : Summarize(label, [nearest], Phrase.Of(PhraseKey.NearestVariant, nearest.Variant ?? ""));
    }

    // poe.ninja has no PoE 2 cut gems: they cost as much as the uncut gem they are cut from.
    private bool IsPoe2CutGem(string nameText, bool exact) =>
        index.Game == NinjaGame.Poe2 && index.ExchangeNames.Resolve(nameText, exact ? 0 : 0.2) == null;

    // Support tier N -> Uncut Support Gem (Level N), persistent spirit gem level L -> Uncut Spirit Gem (Level L),
    // others -> Uncut Skill Gem (Level L); the nearest level if poe.ninja has none.
    private PriceAnswer UncutEquivalent(ClipboardItem item)
    {
        var name = item.Header[0];
        var support = item.ItemClass.StartsWith("Support", StringComparison.Ordinal);
        var kind = support ? "Support" : item.SpiritGem ? "Spirit" : "Skill";
        if ((support ? item.GemTier : item.GemLevel) is not { } level)
            return PriceAnswer.NotFound(name);
        var prefix = $"Uncut {kind} Gem (Level ";
        var nearest = index.ExchangeEntries
            .Where(e => e.Name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(e => (Entry: e, Level: int.TryParse(e.Name[prefix.Length..].TrimEnd(')'), out var l) ? l : -1))
            .Where(x => x.Level > 0)
            .MinBy(x => (Math.Abs(x.Level - level), -x.Level));
        if (nearest.Entry == null)
            return PriceAnswer.NoPrice(Phrase.Of(PhraseKey.NoUncutGems, name));
        var label = support ? name : $"{name} {level}";
        var note = nearest.Level != level ? Phrase.Of(PhraseKey.AsUncutNearest, kind, nearest.Level, level) : Phrase.Of(PhraseKey.AsUncut, kind, nearest.Level);
        return new PriceAnswer("Price", label, nearest.Entry.Value, null, null, note)
        { Change = nearest.Entry.Change, LowData = nearest.Entry.LowData };
    }

    private PriceAnswer Exchange(string nameText, int stack)
    {
        if (index.ExchangeNames.Resolve(nameText) is not { } name)
            return PriceAnswer.NotFound(nameText);
        var entry = index.ByName(name.Name).Where(e => e.IsExchange).MaxBy(e => e.Liquidity);
        if (entry == null)
            return PriceAnswer.NotFound(nameText);
        // A stack: the total is large, the unit price goes to the detail line.
        return (stack > 1
                ? new PriceAnswer("Price", $"{name.Name} ×{stack}", entry.Value * stack, null, null, Phrase.Of(PhraseKey.PerUnit, Money(entry.Value)))
                : new PriceAnswer("Price", name.Name, entry.Value, null, null, null))
            with
        { Change = entry.Change, LowData = entry.LowData };
    }

    private static PriceAnswer Summarize(Phrase name, List<PriceEntry> pool, Phrase? note)
    {
        if (pool.Count == 0)
            return PriceAnswer.NotFound(name);
        var main = pool.MaxBy(e => e.Liquidity)!;
        var min = pool.Min(e => e.Value);
        var max = pool.Max(e => e.Value);
        return (Math.Abs(max - min) < 0.005
                ? new PriceAnswer("Price", name, main.Value, null, null, note)
                : new PriceAnswer("Range", name, main.Value, min, max, note))
            with
        { Change = main.Change, LowData = main.LowData };
    }
}
