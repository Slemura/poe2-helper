namespace PoeHelper.Domain.Crafting;

public enum AffixKind { Prefix, Suffix }

// Other: poe2db sections outside crafting (Breach, Liquid Emotions...), for reference only.
public enum AffixSource { Normal, Desecrated, Essence, Other }

// A poe2db mod of one item class. Tier 1 is the best, as in game; a ladder shares kind, families and text template.
// Weight is a community estimate, null when unknown (poe2db shows 1). Essence-only mods get LadderTag "crafted",
// so a lord mod with the same text and family (Amanamu's: Global Armour...) stays a separate target.
public sealed record AffixMod(
    string Name, int Level, AffixKind Kind, IReadOnlyList<string> Families, int? Weight, string Text, string Template,
    IReadOnlyList<string> Tags, AffixSource Source, string? LadderTag = null)
{
    public int Tier { get; internal set; } = 1;

    // Perfect and corrupted essences and alloys replace a random mod of a rare item; other essences turn a magic item rare.
    public bool PerfectEssence { get; init; }
    // Expedition currency that works as a perfect essence, Crystallisation omens included (poe2db, checked 2026-12-19).
    public bool Alloy { get; init; }
    public int TierCount { get; internal set; } = 1;

    // No orb gives this mod: only an essence or an alloy.
    public bool CraftedOnly => Source == AffixSource.Essence && LadderTag != null;

    public string Category { get; init; } = "";

    // Computed once: it is read hundreds of times per sandbox step.
    public string LadderKey { get; } = $"{(LadderTag != null ? LadderTag + ":" : "")}{Kind}|{string.Join(",", Families)}|{Template}";

    public bool SharesFamily(IEnumerable<string> families) => Families.Any(families.Contains);
}

public sealed record Socketable(string Name, int Level, string Text);

public sealed class ModPool
{
    public required string Page { get; init; }
    public required IReadOnlyList<AffixMod> Normal { get; init; }
    public required IReadOnlyList<AffixMod> Desecrated { get; init; }
    public required IReadOnlyList<AffixMod> Essence { get; init; }
    public IReadOnlyList<AffixMod> Others { get; init; } = [];
    // Runes and soul cores for the class's sockets, with their effect on this class.
    public IReadOnlyList<Socketable> Socketables { get; init; } = [];
    // Non-empty poe2db sections with their mod counts, including non-affix ones (corruption, augments).
    public IReadOnlyList<(string Key, int Count)> Sections { get; init; } = [];
    public DateTime FetchedAt { get; init; }
    // No mod of the class had a known weight: all were given the same one, so chances are rough.
    public bool WeightsGuessed { get; init; }

    // With several matches, the one with the same text wins, then the one with the same tier. Lord mods share a name
    // per lord and kind ("of Kurgal" T1 is a dozen different suffixes), so the name alone does not tell them apart.
    public AffixMod? Find(string name, AffixKind kind, int? tier, IReadOnlyList<string>? lines = null)
    {
        var template = lines is { Count: > 0 } ? ModPages.Template(string.Join(" / ", lines)) : null;
        foreach (var list in new[] { Normal, Essence, Desecrated })
        {
            var found = list.Where(m => m.Kind == kind && string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count == 0)
                continue;
            if (template != null && found.Where(m => m.Template == template).ToList() is { Count: > 0 } same)
                found = same;
            return found.FirstOrDefault(m => m.Tier == tier) ?? found[0];
        }
        return null;
    }

    public AffixMod? FindEssence(AffixKind kind, string template) =>
        Normal.FirstOrDefault(m => m.Kind == kind && m.Template == template) ??
        Essence.Where(m => m.Kind == kind && m.Template == template).OrderByDescending(m => m.Level).FirstOrDefault();

    public IReadOnlyList<AffixMod> Ladder(AffixMod mod) =>
        (mod.Source == AffixSource.Normal ? Normal : mod.Source == AffixSource.Essence ? Essence : Desecrated)
        .Where(m => m.LadderKey == mod.LadderKey).OrderBy(m => m.Tier).ToList();
}
