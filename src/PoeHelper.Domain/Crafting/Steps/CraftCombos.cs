namespace PoeHelper.Domain.Crafting;

// The currency a combination is built on. Tiers (Greater/Perfect orbs, Gnawed/Preserved/Ancient bones) are not part of it.
public enum ComboCurrency { Transmutation, Augmentation, Alchemy, Regal, Exalted, Chaos, Annulment, PerfectEssence, Bone }

// What an omen changes. One omen of each role at most: two of a role contradict each other (Sinistral and Dextral).
// The order is the order in labels: "Exalted Orb + Homogenising Exaltation + Sinistral Exaltation".
public enum OmenRole { Which, Pool, Count, Side, Reroll }

public enum ComboStatus
{
    // Odds are computed and the combination is offered in the steps.
    Computed,
    // Probably allowed by the game, but how the two omens act together is not known: not computed.
    Unverified,
    // Allowed, but it cannot do more than a simpler combination.
    Pointless,
}

public sealed record CraftOmen(string Name, string InLabel, ComboCurrency Currency, OmenRole Role, Phrase Effect,
    AffixKind? Side = null, string? Lord = null);

public sealed record CraftCombo(ComboCurrency Currency, IReadOnlyList<CraftOmen> Omens, ComboStatus Status, Phrase? Note)
{
    public bool Computed => Status == ComboStatus.Computed;
    public AffixKind? Side => Of(OmenRole.Side)?.Side;
    public bool Has(OmenRole role) => Of(role) != null;
    public CraftOmen? Of(OmenRole role) => Omens.FirstOrDefault(o => o.Role == role);

    public string Label(string orb) => orb + string.Concat(Omens.Select(o => " + " + o.InLabel));
    public string[] Currencies(string orb) => [orb, .. Omens.Select(o => o.Name)];
}

// Which omens go with which currency and how they combine; the steps are built from this list, not written one by one.
// Omen effects as on poe2db (checked 2026-12-09). poe2db does not say which omens of one currency stack: the rule here is
// one omen per role, and pairs whose joint effect is not known are listed but not computed.
public static class CraftCombos
{
    private static CraftOmen Omen(string name, ComboCurrency currency, OmenRole role, Phrase effect, AffixKind? side = null, string? lord = null,
        string? shortName = null) =>
        new($"Omen of {name}", shortName ?? name, currency, role, effect, side, lord);

    private static Phrase P(PhraseKey key, params object[] args) => Phrase.Of(key, args);

    public static IReadOnlyList<CraftOmen> Omens { get; } =
    [
        Omen("Sinistral Alchemy", ComboCurrency.Alchemy, OmenRole.Side, P(PhraseKey.OmenMaxPrefixes), AffixKind.Prefix),
        Omen("Dextral Alchemy", ComboCurrency.Alchemy, OmenRole.Side, P(PhraseKey.OmenMaxSuffixes), AffixKind.Suffix),

        Omen("Homogenising Coronation", ComboCurrency.Regal, OmenRole.Pool, P(PhraseKey.OmenSameType)),
        Omen("Sinistral Coronation", ComboCurrency.Regal, OmenRole.Side, P(PhraseKey.OmenAddsPrefix), AffixKind.Prefix),
        Omen("Dextral Coronation", ComboCurrency.Regal, OmenRole.Side, P(PhraseKey.OmenAddsSuffix), AffixKind.Suffix),

        Omen("Homogenising Exaltation", ComboCurrency.Exalted, OmenRole.Pool, P(PhraseKey.OmenSameType)),
        Omen("Greater Exaltation", ComboCurrency.Exalted, OmenRole.Count, P(PhraseKey.OmenAddsTwo)),
        Omen("Sinistral Exaltation", ComboCurrency.Exalted, OmenRole.Side, P(PhraseKey.OmenAddsPrefix), AffixKind.Prefix),
        Omen("Dextral Exaltation", ComboCurrency.Exalted, OmenRole.Side, P(PhraseKey.OmenAddsSuffix), AffixKind.Suffix),

        Omen("Whittling", ComboCurrency.Chaos, OmenRole.Which, P(PhraseKey.OmenRemovesLowest)),
        Omen("Sinistral Erasure", ComboCurrency.Chaos, OmenRole.Side, P(PhraseKey.OmenRemovesPrefix), AffixKind.Prefix),
        Omen("Dextral Erasure", ComboCurrency.Chaos, OmenRole.Side, P(PhraseKey.OmenRemovesSuffix), AffixKind.Suffix),

        Omen("Light", ComboCurrency.Annulment, OmenRole.Which, P(PhraseKey.OmenRemovesDesecrated)),
        Omen("Greater Annulment", ComboCurrency.Annulment, OmenRole.Count, P(PhraseKey.OmenRemovesTwo)),
        Omen("Sinistral Annulment", ComboCurrency.Annulment, OmenRole.Side, P(PhraseKey.OmenRemovesPrefix), AffixKind.Prefix),
        Omen("Dextral Annulment", ComboCurrency.Annulment, OmenRole.Side, P(PhraseKey.OmenRemovesSuffix), AffixKind.Suffix),

        Omen("Sinistral Crystallisation", ComboCurrency.PerfectEssence, OmenRole.Side, P(PhraseKey.OmenRemovesPrefix), AffixKind.Prefix),
        Omen("Dextral Crystallisation", ComboCurrency.PerfectEssence, OmenRole.Side, P(PhraseKey.OmenRemovesSuffix), AffixKind.Suffix),

        Omen("the Blackblooded", ComboCurrency.Bone, OmenRole.Pool, P(PhraseKey.OmenLordMod, "Kurgal"), lord: "Kurgal",
            shortName: "Omen of the Blackblooded"),
        Omen("the Liege", ComboCurrency.Bone, OmenRole.Pool, P(PhraseKey.OmenLordMod, "Amanamu"), lord: "Amanamu", shortName: "Omen of the Liege"),
        Omen("the Sovereign", ComboCurrency.Bone, OmenRole.Pool, P(PhraseKey.OmenLordMod, "Ulaman"), lord: "Ulaman", shortName: "Omen of the Sovereign"),
        Omen("Sinistral Necromancy", ComboCurrency.Bone, OmenRole.Side, P(PhraseKey.OmenAddsPrefix), AffixKind.Prefix),
        Omen("Dextral Necromancy", ComboCurrency.Bone, OmenRole.Side, P(PhraseKey.OmenAddsSuffix), AffixKind.Suffix),
        Omen("Abyssal Echoes", ComboCurrency.Bone, OmenRole.Reroll, P(PhraseKey.OmenRerollReveal)),
    ];

    // Crafting omens left out of the steps, and why.
    public static IReadOnlyList<(string Omen, Phrase Why)> Ignored { get; } =
    [
        ("Omen of Catalysing Exaltation", P(PhraseKey.OmenIgnoredCatalyst)),
        ("Omen of Sanctification", P(PhraseKey.OmenIgnoredSanctify)),
        ("Omen of the Blessed", P(PhraseKey.OmenIgnoredImplicit)),
        ("Omen of Corruption", P(PhraseKey.OmenIgnoredCorrupts)),
        ("Omen of Putrefaction", P(PhraseKey.OmenIgnoredCorrupts)),
        ("Omen of Chance", P(PhraseKey.OmenIgnoredUnique)),
        ("Omen of the Ancients", P(PhraseKey.OmenIgnoredUnique)),
        ("Omen of Chaotic Rarity", P(PhraseKey.OmenIgnoredWaystone)),
        ("Omen of Chaotic Quantity", P(PhraseKey.OmenIgnoredWaystone)),
        ("Omen of Chaotic Monsters", P(PhraseKey.OmenIgnoredWaystone)),
        ("Omen of Chaotic Effectiveness", P(PhraseKey.OmenIgnoredWaystone)),
        ("Omen of Recombination", P(PhraseKey.OmenIgnoredUnknown)),
    ];

    public static IReadOnlyList<ComboCurrency> Currencies { get; } = Enum.GetValues<ComboCurrency>();

    // The order roles are varied in, outermost first: it keeps related rows together in the steps
    // (all Homogenising variants after the plain and Greater ones).
    private static OmenRole[] Order(ComboCurrency currency) => currency switch
    {
        ComboCurrency.Exalted => [OmenRole.Pool, OmenRole.Count, OmenRole.Side],
        ComboCurrency.Regal => [OmenRole.Pool, OmenRole.Side],
        ComboCurrency.Chaos => [OmenRole.Side, OmenRole.Which],
        ComboCurrency.Annulment => [OmenRole.Which, OmenRole.Count, OmenRole.Side],
        ComboCurrency.Bone => [OmenRole.Pool, OmenRole.Reroll, OmenRole.Side],
        _ => [OmenRole.Side],
    };

    // Every combination of the currency: the plain currency first, then each choice of at most one omen per role.
    public static IEnumerable<CraftCombo> For(ComboCurrency currency)
    {
        var omens = Omens.Where(o => o.Currency == currency).ToList();
        IEnumerable<List<CraftOmen>> sets = [[]];
        foreach (var role in Order(currency))
        {
            var ofRole = omens.Where(o => o.Role == role).ToList();
            if (ofRole.Count == 0)
                continue;
            var outer = sets;
            sets = outer.SelectMany(set => new List<CraftOmen>?[] { null }.Concat(ofRole.Select(o => (List<CraftOmen>?)[o]))
                .Select(add => add == null ? set : [.. set, .. add]));
        }
        foreach (var set in sets)
        {
            var sorted = set.OrderBy(o => o.Role).ToList();
            var (status, note) = Judge(currency, sorted);
            yield return new CraftCombo(currency, sorted, status, note);
        }
    }

    public static IEnumerable<CraftCombo> All => Currencies.SelectMany(For);

    // The game name the combinations of a currency are labelled with in the list (tiers and bone types left out).
    public static string Orb(ComboCurrency currency) => currency switch
    {
        ComboCurrency.Transmutation => "Orb of Transmutation",
        ComboCurrency.Augmentation => "Orb of Augmentation",
        ComboCurrency.Alchemy => "Orb of Alchemy",
        ComboCurrency.Regal => "Regal Orb",
        ComboCurrency.Exalted => "Exalted Orb",
        ComboCurrency.Chaos => "Chaos Orb",
        ComboCurrency.Annulment => "Orb of Annulment",
        ComboCurrency.PerfectEssence => "Perfect Essence",
        _ => "Collarbone / Jawbone / Rib",
    };

    private static (ComboStatus, Phrase?) Judge(ComboCurrency currency, List<CraftOmen> set)
    {
        bool Has(OmenRole role) => set.Any(o => o.Role == role);
        return currency switch
        {
            // Which mod the second Greater Exaltation mod matches (the item's or the first added) is not known.
            ComboCurrency.Exalted when Has(OmenRole.Pool) && Has(OmenRole.Count) => (ComboStatus.Unverified, P(PhraseKey.ComboUnverified)),
            // Whittling with Erasure: the lowest of all mods or of that side, unknown.
            ComboCurrency.Chaos when Has(OmenRole.Which) && Has(OmenRole.Side) => (ComboStatus.Unverified, P(PhraseKey.ComboUnverified)),
            // An item has one desecrated mod at most: a second omen with Light changes nothing.
            ComboCurrency.Annulment when Has(OmenRole.Which) && set.Count > 1 => (ComboStatus.Pointless, P(PhraseKey.ComboOneDesecrated)),
            _ => (ComboStatus.Computed, null),
        };
    }
}
