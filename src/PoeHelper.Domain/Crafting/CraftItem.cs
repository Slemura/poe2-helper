using System.Text.RegularExpressions;

namespace PoeHelper.Domain.Crafting;

public enum ModOrigin { Normal, Essence, Desecrated, Fractured }

// Parsed from Ctrl+Alt+C: { Desecrated Prefix Modifier "Unassailable" (Tier: 1) — Energy Shield }. Name is null while unrevealed.
public sealed record CraftMod(AffixKind Kind, ModOrigin Origin, string? Name, int? Tier, IReadOnlyList<string> Tags, IReadOnlyList<string> Lines);

public sealed record CraftItem(
    string ItemClass, string Rarity, string Name, string BaseType, int ItemLevel,
    bool HasArmour, bool HasEvasion, bool HasEnergyShield, bool Corrupted, IReadOnlyList<CraftMod> Mods)
{
    private static readonly Regex Header = new(
        @"^\{ (?:(?<origin>Crafted|Desecrated|Fractured) )?(?<kind>Prefix|Suffix) Modifier(?: ""(?<name>[^""]+)"")?(?: \(Tier: (?<tier>\d+)\))?(?: — (?<tags>.+?))? \}$",
        RegexOptions.Compiled);

    // "Can have 1 additional Crafted Modifiers": the Astrid's Creativity rune.
    private static readonly Regex MoreCrafted = new(@"^Can have (?<n>\d+) additional Crafted Modifiers?\b", RegexOptions.Compiled);

    // Mods of essences and alloys share one limit: one per item since 0.5.0. What the game does with a second one is not
    // documented, so nothing here offers it.
    public int MaxCrafted { get; init; } = 1;
    public bool CraftedFull => Mods.Count(m => m.Origin == ModOrigin.Essence) >= MaxCrafted;

    // Attack weapons only; kept as copied (with the mods it showed) when the sandbox changes the mods.
    public WeaponProperties? Weapon { get; init; }

    // null: not an item with affixes (currency, gem...).
    public static CraftItem? Parse(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        if (lines.Length < 3 || !lines[0].StartsWith("Item Class: ", StringComparison.Ordinal))
            return null;
        var itemClass = lines[0]["Item Class: ".Length..].Trim();
        var rarity = lines[1].StartsWith("Rarity: ", StringComparison.Ordinal) ? lines[1]["Rarity: ".Length..].Trim() : "";
        if (rarity is not ("Normal" or "Magic" or "Rare"))
            return null;

        // Rare items have a name and a base line, normal and magic items a single line.
        var header = lines.Skip(2).TakeWhile(l => l != "--------").Where(l => l.Length > 0).ToList();
        var name = header.FirstOrDefault() ?? "";
        var baseType = header.Count > 1 ? header[1] : name;

        int ilvl = 0, maxCrafted = 1;
        bool armour = false, evasion = false, es = false, corrupted = false;
        var mods = new List<CraftMod>();
        for (var i = 2; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith("Item Level: ", StringComparison.Ordinal))
                _ = int.TryParse(line["Item Level: ".Length..], out ilvl);
            else if (line.StartsWith("Armour: ", StringComparison.Ordinal))
                armour = true;
            else if (line.StartsWith("Evasion Rating: ", StringComparison.Ordinal))
                evasion = true;
            else if (line.StartsWith("Energy Shield: ", StringComparison.Ordinal))
                es = true;
            else if (MoreCrafted.Match(line) is { Success: true } more)
                maxCrafted += int.Parse(more.Groups["n"].Value);
            else if (line == "Corrupted")
                corrupted = true;
            else if (Header.Match(line) is { Success: true } m)
            {
                var values = new List<string>();
                for (var j = i + 1; j < lines.Length && !lines[j].StartsWith('{') && lines[j] != "--------"; j++)
                    if (lines[j].Trim().Length > 0)
                        values.Add(lines[j].Trim());
                mods.Add(new CraftMod(
                    m.Groups["kind"].Value == "Prefix" ? AffixKind.Prefix : AffixKind.Suffix,
                    m.Groups["origin"].Value switch { "Crafted" => ModOrigin.Essence, "Desecrated" => ModOrigin.Desecrated, "Fractured" => ModOrigin.Fractured, _ => ModOrigin.Normal },
                    m.Groups["name"].Success ? m.Groups["name"].Value : null,
                    m.Groups["tier"].Success ? int.Parse(m.Groups["tier"].Value) : null,
                    m.Groups["tags"].Success ? m.Groups["tags"].Value.Split(" — ")[0].Split(", ") : [],
                    values));
            }
        }
        return new CraftItem(itemClass, rarity, name, baseType, ilvl, armour, evasion, es, corrupted, mods)
        {
            Weapon = WeaponProperties.Parse(lines, mods),
            MaxCrafted = maxCrafted,
        };
    }

    // Only Ctrl+Alt+C adds "{ ... Modifier }" headers.
    public static bool HasAdvancedMods(string text) => text.Contains(" Modifier", StringComparison.Ordinal) && text.Contains("{ ", StringComparison.Ordinal);
}

// Match is null when the mod is not in poe2db (changed by corruption, for example).
public sealed record ModInfo(CraftMod Mod, AffixMod? Match, int? TierCount, int? BestTierAtIlvl);

public sealed record CraftAnalysis(CraftItem Item, ModPool Pool, IReadOnlyList<ModInfo> Mods, int MaxPrefixes, int MaxSuffixes)
{
    public int Prefixes => Item.Mods.Count(m => m.Kind == AffixKind.Prefix);
    public int Suffixes => Item.Mods.Count(m => m.Kind == AffixKind.Suffix);

    // Mods of these families can no longer roll.
    public IReadOnlySet<string> BlockedFamilies => Mods.Where(m => m.Match != null).SelectMany(m => m.Match!.Families).ToHashSet();

    public static CraftAnalysis Create(CraftItem item, ModPool pool)
    {
        var infos = item.Mods.Select(mod =>
        {
            var match = mod.Name == null ? null : pool.Find(mod.Name, mod.Kind, mod.Tier, mod.Lines);
            // A Perfect essence mod shows up as "Essences" without a tier: match it by text.
            if (match == null && mod.Origin == ModOrigin.Essence && mod.Lines.Count > 0)
                match = pool.FindEssence(mod.Kind, ModPages.Template(string.Join(" / ", mod.Lines)));
            if (match == null || match.Source == AffixSource.Essence)
                return new ModInfo(mod, match, null, null);
            var ladder = pool.Ladder(match);
            var best = ladder.Where(m => m.Level <= item.ItemLevel).Select(m => (int?)m.Tier).Min();
            return new ModInfo(mod, match, ladder.Count, best);
        }).ToList();
        var (maxPrefixes, maxSuffixes) = Slots(item);
        return new CraftAnalysis(item, pool, infos, maxPrefixes, maxSuffixes);
    }

    // Rare 3+3 (jewels 2+2), magic 1+1, normal none.
    public static (int Prefixes, int Suffixes) Slots(CraftItem item) => item.Rarity switch
    {
        "Rare" when item.ItemClass == "Jewels" => (2, 2),
        "Rare" => (3, 3),
        "Magic" => (1, 1),
        _ => (0, 0),
    };
}
