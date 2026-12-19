namespace PoeHelper.Domain.Pricing;

// SmallUnit: prices below 1 div are shown in it (PoE 1 chaos, PoE 2 exalted). Type names checked 2026-12.
public sealed record NinjaGame(string Id, string SmallUnit, string SmallSymbol, string[] ExchangeTypes, string[] StashTypes)
{
    public string Title => Id == "poe2" ? "PoE 2" : "PoE 1";

    // Exchange items traded in fewer units are marked as low data. PoE 2 volumes are far lower (median ~3 vs ~100),
    // so its threshold marks about every fourth or fifth item.
    public double MinUnitsTraded { get; init; } = 5;

    public static readonly NinjaGame Poe1 = new("poe1", "chaos", "c",
    [
        "Currency",
        "Fragment",
        "Essence",
        "Oil",
        "DivinationCard",
        "Fossil",
        "Resonator",
        "DeliriumOrb",
        "Omen",
        "Tattoo",
        "Artifact",
        "Runegraft",
        "AllflameEmber",
    ],
    [
        "UniqueWeapon",
        "UniqueArmour",
        "UniqueAccessory",
        "UniqueFlask",
        "UniqueJewel",
        "UniqueRelic",
        "UniqueTincture",
        "UniqueMap",
        "SkillGem",
    ]);

    // PoE 2 prices on poe.ninja are in divine, the exalted rate is in core.rates. Line support gems and uncut gems
    // are exchange items; there is no gem section.
    public static readonly NinjaGame Poe2 = new("poe2", "exalted", "ex",
    [
        "Currency",
        "Fragments",
        "Abyss",
        "UncutGems",
        "LineageSupportGems",
        "Essences",
        "SoulCores",
        "Idols",
        "Runes",
        "Ritual",
        "Expedition",
        "Delirium",
        "Breach",
        "Verisium",
        "Forgemarks",
    ],
    [
        "UniqueWeapons",
        "UniqueArmours",
        "UniqueAccessories",
        "UniqueFlasks",
        "UniqueCharms",
        "UniqueJewels",
        "UniqueSanctumRelics",
        "UniqueTablets",
    ])
    { MinUnitsTraded = 1 };

    public static readonly NinjaGame[] All = [Poe1, Poe2];

    public static NinjaGame For(string id) => id == "poe2" ? Poe2 : Poe1;
}
