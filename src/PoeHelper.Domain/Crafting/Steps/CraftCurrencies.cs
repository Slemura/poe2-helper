namespace PoeHelper.Domain.Crafting;

public static class CraftCurrencies
{
    public static string Tiered(string name, int tier) => tier switch { 1 => $"Greater {name}", 2 => $"Perfect {name}", _ => name };

    public static string? Bone(string itemClass) => itemClass switch
    {
        "Amulets" or "Rings" or "Belts" => "Collarbone",
        "Body Armours" or "Helmets" or "Gloves" or "Boots" or "Shields" or "Bucklers" or "Foci" => "Rib",
        "Quivers" or "One Hand Maces" or "Two Hand Maces" or "Spears" or "Quarterstaves" or "Bows" or "Crossbows" or "Wands"
            or "Staves" or "Sceptres" or "Talismans" or "Flails" or "Claws" or "Daggers" or "One Hand Swords" or "Two Hand Swords"
            or "One Hand Axes" or "Two Hand Axes" or "Traps" => "Jawbone",
        _ => null,
    };
}
