using System.Globalization;
using System.Text.RegularExpressions;

namespace PoeHelper.Domain.Crafting;

// RevealPool: with the Abyssal Echoes omen, the candidates to reroll the reveal options from; null when it cannot reroll.
public sealed record SimResult(CraftItem Item, Phrase Summary, int? RevealIndex = null, IReadOnlyList<AffixMod>? RevealOptions = null,
    IReadOnlyList<AffixMod>? RevealPool = null);

// Applies a step to a copy of the item with a random outcome, by the rules and weights NextStep uses for its odds.
// Values roll uniformly within the tier. Lord mods are not offered on reveal: their weights are unknown.
public static partial class CraftSim
{
    [GeneratedRegex(@"\((?<a>-?\d+(?:\.\d+)?)–(?<b>-?\d+(?:\.\d+)?)\)")]
    private static partial Regex Range();

    public static SimResult Apply(CraftAnalysis analysis, StepSpec spec, Random rng)
    {
        var item = analysis.Item;
        var pool = analysis.Pool;
        var ilvl = item.ItemLevel > 0 ? item.ItemLevel : 100;
        var mods = analysis.Mods.Select(i => (i.Mod, i.Match)).ToList();
        var rarity = spec.Rarity ?? item.Rarity;
        var (maxPrefixes, maxSuffixes) = CraftAnalysis.Slots(item with { Rarity = rarity });
        var notes = new List<Phrase>();

        bool Free(AffixKind kind) => mods.Count(m => m.Mod.Kind == kind) < (kind == AffixKind.Prefix ? maxPrefixes : maxSuffixes);
        HashSet<string> Taken() => mods.Where(m => m.Match != null).SelectMany(m => m.Match!.Families).ToHashSet();
        // Homogenising omens: only mods sharing a tag with a mod already on the item.
        var sameTags = spec.SameType ? SameTypeTags(analysis) : null;
        List<AffixMod> Candidates(int min, AffixKind? only) => ModCandidates.Normal(pool, ilvl, Taken(), Free, min, only)
            .Where(m => sameTags == null || m.Tags.Any(sameTags.Contains)).ToList();

        bool AddOne(int min, AffixKind? only)
        {
            if (Pick(Candidates(min, only), rng) is not { } mod)
            {
                notes.Add(Phrase.Of(PhraseKey.NoSuitableModsSim));
                return false;
            }
            var rolled = Rolled(mod, ModOrigin.Normal, rng);
            mods.Add((rolled, mod));
            notes.Add(Phrase.Of(PhraseKey.SimAdded, Describe(rolled)));
            return true;
        }

        CraftItem Result() => item with { Rarity = rarity, Mods = mods.Select(m => m.Mod).ToList() };

        switch (spec.Action)
        {
            case StepAction.Add:
                for (var i = 0; i < spec.Count; i++)
                {
                    // Sinistral/Dextral Alchemy: that kind up to its maximum, the rest of the other kind.
                    var only = spec.Fill is { } fill ? (Free(fill) ? fill : fill == AffixKind.Prefix ? AffixKind.Suffix : AffixKind.Prefix) : spec.Only;
                    if (!AddOne(spec.MinLevel, only))
                        break;
                }
                break;

            case StepAction.Chaos:
            case StepAction.Annul:
                var removable = Removable(mods, spec.Remove);
                if (removable.Count == 0)
                    return new SimResult(item, Phrase.Of(PhraseKey.SimNothingToRemove));
                var removed = removable[rng.Next(removable.Count)];
                mods.Remove(removed);
                // Greater Annulment removes a second mod.
                for (var extra = 1; spec.Action == StepAction.Annul && extra < spec.Count; extra++)
                    if (Removable(mods, spec.Remove) is { Count: > 0 } more)
                        mods.Remove(more[rng.Next(more.Count)]);
                if (spec.Action == StepAction.Chaos && Candidates(spec.MinLevel, null).Count == 0)
                    return new SimResult(item, spec.MinLevel > 0 ? Phrase.Of(PhraseKey.NoModsOfLevel, spec.MinLevel, ilvl) : Phrase.Of(PhraseKey.NoSuitableModsSim));
                notes.Add(Phrase.Of(PhraseKey.SimRemoved, Describe(removed.Mod)));
                if (spec.Action == StepAction.Chaos)
                    AddOne(spec.MinLevel, null);
                break;

            case StepAction.Divine:
                // Every value rolls again within its tier; fractured mods do not change.
                for (var i = 0; i < mods.Count; i++)
                    if (mods[i].Mod.Origin != ModOrigin.Fractured && mods[i].Mod.Lines.Count > 0)
                        mods[i] = (mods[i].Mod with { Lines = mods[i].Mod.Lines.Select(l => Reroll(l, rng)).ToList() }, mods[i].Match);
                notes.Add(Phrase.Of(PhraseKey.SimRerolled));
                break;

            case StepAction.Fracture:
                if (mods.Count < 4 || mods.Any(m => m.Mod.Origin == ModOrigin.Fractured))
                    return new SimResult(item, Phrase.Of(PhraseKey.SimCannotFracture));
                var index = rng.Next(mods.Count);
                mods[index] = (mods[index].Mod with { Origin = ModOrigin.Fractured }, mods[index].Match);
                notes.Add(Phrase.Of(PhraseKey.SimFractured, Describe(mods[index].Mod)));
                break;

            case StepAction.Desecrate:
                // An item can have only one desecrated mod.
                if (mods.Any(m => m.Mod.Origin == ModOrigin.Desecrated))
                    return new SimResult(item, Phrase.Of(PhraseKey.SimHasDesecrated));
                List<AffixMod> options, revealPool;
                AffixMod sample;
                if (spec.Lord is { } lord)
                {
                    // Lord omen: three different mods of that lord, equally likely as their weights are unknown.
                    var lordMods = ModCandidates.Lord(pool, ilvl, Taken(), k => Free(k) && (spec.Only == null || k == spec.Only), spec.MinLevel, lord);
                    if (lordMods.Count == 0)
                        return new SimResult(item, Phrase.Of(PhraseKey.NoLordMods, lord));
                    sample = lordMods[rng.Next(lordMods.Count)];
                    revealPool = lordMods.Where(m => m.Kind == sample.Kind).Select(m => m with { Weight = 1 }).ToList();
                    options = RevealOptions(revealPool, rng);
                }
                else
                {
                    // The mod kind is decided on desecration as if a normal mod rolled; the mod itself on reveal.
                    if (Pick(Candidates(spec.MinLevel, spec.Only), rng) is not { } normal)
                        return new SimResult(item, Phrase.Of(PhraseKey.NoSuitableModsSim));
                    sample = normal;
                    revealPool = Candidates(spec.MinLevel, sample.Kind);
                    options = RevealOptions(revealPool, rng);
                }
                mods.Add((new CraftMod(sample.Kind, ModOrigin.Desecrated, null, null, [], []), null));
                return new SimResult(Result(), Phrase.Of(sample.Kind == AffixKind.Prefix ? PhraseKey.SimHiddenPrefix : PhraseKey.SimHiddenSuffix),
                    mods.Count - 1, options, spec.Echo ? revealPool : null);

            case StepAction.Essence when spec.Essence is { } essence:
                // An essence mod becomes the normal ladder tier with the same text, if any, so it parses as a normal mod.
                var asNormal = pool.Normal.FirstOrDefault(m => m.Kind == essence.Kind && m.Text == essence.Text);
                var essenceMod = asNormal ?? essence;
                bool Fits(List<(CraftMod Mod, AffixMod? Match)> on) =>
                    on.Count(m => m.Mod.Kind == essence.Kind) < (essence.Kind == AffixKind.Prefix ? maxPrefixes : maxSuffixes) &&
                    !essence.SharesFamily(on.Where(m => m.Match != null).SelectMany(m => m.Match!.Families));
                if (essence.PerfectEssence)
                {
                    // Remove a random mod among those whose removal lets the essence mod fit.
                    var canRemove = Removable(mods, spec.Remove).Where(r => Fits(mods.Where(m => m != r).ToList())).ToList();
                    if (canRemove.Count == 0)
                        return new SimResult(item, Phrase.Of(PhraseKey.EssenceWontFit));
                    var gone = canRemove[rng.Next(canRemove.Count)];
                    mods.Remove(gone);
                    notes.Add(Phrase.Of(PhraseKey.SimRemoved, Describe(gone.Mod)));
                }
                else if (!Fits(mods))
                    return new SimResult(item, Phrase.Of(PhraseKey.SimEssenceFamilyTaken));
                var rolledEssence = Rolled(essenceMod, ModOrigin.Essence, rng);
                mods.Add((rolledEssence, essenceMod));
                notes.Add(Phrase.Of(PhraseKey.SimAdded, Describe(rolledEssence)));
                break;
        }
        return new SimResult(Result(), Phrase.Join(notes));
    }

    public static CraftItem Reveal(CraftItem item, int index, AffixMod choice, Random rng)
    {
        var mods = item.Mods.ToList();
        mods[index] = Rolled(choice, ModOrigin.Desecrated, rng);
        return item with { Mods = mods };
    }

    public static CraftItem BlankItem(ModPage page, int ilvl, string name, string baseType)
    {
        var id = page.Id;
        return new CraftItem(page.Group == ModPageGroup.Jewels ? "Jewels" : AffixSources.ItemClassOf(id), "Normal", name, baseType,
            ilvl, id.Contains("_str"), id.Contains("_dex"), id.Contains("_int"), false, []);
    }

    // "+15(10-19) to maximum Life", as in Ctrl+Alt+C.
    public static CraftMod Rolled(AffixMod mod, ModOrigin origin, Random rng) =>
        new(mod.Kind, origin, mod.Name, mod.Tier, mod.Tags, mod.Text.Split(" / ").Select(l => RollLine(l, rng)).ToList());

    [GeneratedRegex(@"(?<v>-?\d+(?:\.\d+)?)\((?<a>-?\d+(?:\.\d+)?)-(?<b>-?\d+(?:\.\d+)?)\)")]
    private static partial Regex RolledValue();

    private static string Reroll(string line, Random rng) =>
        RolledValue().Replace(line, m =>
        {
            var (a, b) = (m.Groups["a"].Value, m.Groups["b"].Value);
            var lo = double.Parse(a, CultureInfo.InvariantCulture);
            var hi = double.Parse(b, CultureInfo.InvariantCulture);
            if (lo > hi)
                (lo, hi) = (hi, lo);
            var digits = Math.Max(Decimals(a), Decimals(b));
            var value = digits == 0 ? rng.Next((int)lo, (int)hi + 1) : Math.Round(lo + rng.NextDouble() * (hi - lo), digits);
            return value.ToString(CultureInfo.InvariantCulture) + $"({a}-{b})";
        });

    private static string RollLine(string line, Random rng) =>
        Range().Replace(line, m =>
        {
            var (a, b) = (m.Groups["a"].Value, m.Groups["b"].Value);
            var lo = double.Parse(a, CultureInfo.InvariantCulture);
            var hi = double.Parse(b, CultureInfo.InvariantCulture);
            if (lo > hi)
                (lo, hi) = (hi, lo);
            var digits = Math.Max(Decimals(a), Decimals(b));
            var value = digits == 0
                ? rng.Next((int)lo, (int)hi + 1)
                : Math.Round(lo + rng.NextDouble() * (hi - lo), digits);
            return $"{value.ToString(CultureInfo.InvariantCulture)}({a}-{b})";
        });

    private static int Decimals(string number) => number.IndexOf('.') is var dot and >= 0 ? number.Length - dot - 1 : 0;

    // Fractured mods are never removed, as in NextStep.
    public static HashSet<string> SameTypeTags(CraftAnalysis analysis) =>
        analysis.Mods.Where(m => m.Match != null).SelectMany(m => m.Match!.Tags).ToHashSet();

    // Indexes of the item's mods (in analysis order) that a removal with this rule can take: Whittling, Erasure, omens of Annulment.
    public static IReadOnlyList<int> RemovalCandidates(CraftAnalysis analysis, RemoveRule rule)
    {
        var mods = analysis.Mods.Select(i => (i.Mod, i.Match)).ToList();
        var picked = Removable(mods, rule);
        return mods.Select((m, i) => (m, i)).Where(x => picked.Contains(x.m)).Select(x => x.i).ToList();
    }

    private static List<(CraftMod Mod, AffixMod? Match)> Removable(List<(CraftMod Mod, AffixMod? Match)> mods, RemoveRule rule)
    {
        var removable = mods.Where(m => m.Mod.Origin != ModOrigin.Fractured).ToList();
        return rule switch
        {
            RemoveRule.Lowest when removable.Count > 0 =>
                removable.Where(m => (m.Match?.Level ?? 0) == removable.Min(x => x.Match?.Level ?? 0)).ToList(),
            RemoveRule.Prefix => removable.Where(m => m.Mod.Kind == AffixKind.Prefix).ToList(),
            RemoveRule.Suffix => removable.Where(m => m.Mod.Kind == AffixKind.Suffix).ToList(),
            RemoveRule.Desecrated => removable.Where(m => m.Mod.Origin == ModOrigin.Desecrated).ToList(),
            _ => removable,
        };
    }

    // Up to 3 options from different ladders, each picked by weight.
    public static List<AffixMod> RevealOptions(IReadOnlyList<AffixMod> candidates, Random rng)
    {
        var options = new List<AffixMod>();
        var left = candidates.ToList();
        while (options.Count < 3 && Pick(left, rng) is { } mod)
        {
            options.Add(mod);
            left.RemoveAll(m => m.LadderKey == mod.LadderKey);
        }
        return options;
    }

    public static AffixMod? Pick(IReadOnlyList<AffixMod> candidates, Random rng)
    {
        double total = candidates.Sum(m => m.Weight ?? 0);
        if (total <= 0)
            return null;
        var x = rng.NextDouble() * total;
        foreach (var m in candidates)
        {
            x -= m.Weight ?? 0;
            if (x < 0)
                return m;
        }
        return candidates[^1];
    }

    public static Phrase Describe(CraftMod mod)
    {
        var tier = mod.Tier is { } t ? $"T{t} " : "";
        return mod.Lines.Count > 0 ? tier + string.Join(" / ", mod.Lines) : Phrase.Of(PhraseKey.UnrevealedMod, tier);
    }
}
