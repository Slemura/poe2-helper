using System.Text.RegularExpressions;
using PoeHelper.Domain.Crafting;

namespace PoeHelper.Domain.Farming;

public enum FarmModMark { Neutral, Want, Avoid, Unknown }

// Text: mod lines joined with " / ", values as in game without tier ranges.
public sealed record FarmItemMod(string Text, FarmMod? Mod, FarmModMark Mark);

// No problems means the item fits.
public sealed record FarmPartResult(FarmPart Part, IReadOnlyList<Phrase> Problems, IReadOnlyList<FarmItemMod> Mods)
{
    public bool Ok => Problems.Count == 0;
}

// Ctrl+Alt+C verdict: a waystone or tablet against the active preset parts of its kind (tablets: same type or any).
// Fitting one part is enough; otherwise the part with the fewest problems is shown. Best is null when no part applies.
public sealed record FarmVerdict(
    FarmItemKind Item, string BaseType, TabletType? Tablet, int? Tier, bool Unidentified,
    FarmPartResult? Best, IReadOnlyList<FarmPartResult> Parts, IReadOnlyList<FarmItemMod> Mods)
{
    public bool Ok => Best?.Ok == true;

    public static FarmItemKind? KindOf(string itemClass) =>
        itemClass == "Waystones" ? FarmItemKind.Waystone :
        itemClass.Contains("Tablet", StringComparison.OrdinalIgnoreCase) ? FarmItemKind.Tablet : null;

    // null: not a waystone or tablet, or no mod data for its kind.
    public static FarmVerdict? Check(string text, FarmPreset preset, Func<FarmItemKind, FarmModPool?> pools)
    {
        if (CraftItem.Parse(text) is not { } item || KindOf(item.ItemClass) is not { } kind || pools(kind) is not { } pool)
            return null;
        var tablet = kind == FarmItemKind.Tablet ? FarmMods.TabletOfBase(item.BaseType) : null;
        int? tier = kind == FarmItemKind.Waystone && Regex.Match(item.BaseType, @"\(Tier (\d+)\)") is { Success: true } m
            ? int.Parse(m.Groups[1].Value)
            : null;
        var unidentified = text.Replace("\r", "").Split('\n').Any(l => l.Trim() == "Unidentified");
        var props = FarmMods.Properties(text);
        var mods = item.Mods.Select(x => (Lines: x.Lines, Mod: pool.Find(x.Lines, x.Kind))).ToList();

        var results = preset.Parts
            .Where(p => p.Item == kind && (kind != FarmItemKind.Tablet || p.Tablet == null || p.Tablet == tablet))
            .Select(p => Judge(p, tier, unidentified, props, mods))
            .ToList();
        var best = results.FirstOrDefault(r => r.Ok) ?? results.OrderBy(r => r.Problems.Count).FirstOrDefault();
        var neutral = mods.Select(x => new FarmItemMod(ShownText(x.Lines), x.Mod, x.Mod == null ? FarmModMark.Unknown : FarmModMark.Neutral)).ToList();
        return new FarmVerdict(kind, item.BaseType, tablet, tier, unidentified, best, results, best?.Mods ?? neutral);
    }

    private static FarmPartResult Judge(FarmPart part, int? tier, bool unidentified,
        IReadOnlyDictionary<FarmRewardKind, double> props, List<(IReadOnlyList<string> Lines, FarmMod? Mod)> mods)
    {
        var problems = new List<Phrase>();
        if (part.Item == FarmItemKind.Waystone && !part.AnyTier && tier is { } t)
        {
            int min = Math.Max(1, part.TierMin), max = part.TierMax is > 0 ? part.TierMax : 16;
            if (t < min || t > max)
                problems.Add(min == max ? Phrase.Of(PhraseKey.WrongTier, t, min) : Phrase.Of(PhraseKey.WrongTierRange, t, min, max));
        }
        foreach (var (kind, value) in part.Thresholds.Where(p => p.Value > 0).OrderBy(p => p.Key))
        {
            var have = props.GetValueOrDefault(kind);
            if (have < value && FarmMods.PropertyNames.TryGetValue(kind, out var name))
                problems.Add(Phrase.Of(PhraseKey.ThresholdLow, name, have, value));
        }

        var want = part.Keys(FarmRuleMode.Want).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var avoid = part.Keys(FarmRuleMode.Avoid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A wanted mod below its minimum does not count and becomes a problem.
        var low = new List<Phrase>();
        bool Enough(IReadOnlyList<string> lines, FarmMod mod)
        {
            if (part.MinOf(mod.Key) is not { } min || FarmMods.FirstValue(lines) is not { } value || value >= min)
                return true;
            low.Add(Phrase.Of(PhraseKey.ValueLow, ShownText(lines), value, min));
            return false;
        }
        var marked = mods.Select(x => new FarmItemMod(ShownText(x.Lines), x.Mod,
            x.Mod == null ? FarmModMark.Unknown :
            avoid.Contains(x.Mod.Key) ? FarmModMark.Avoid :
            want.Contains(x.Mod.Key) && Enough(x.Lines, x.Mod) ? FarmModMark.Want : FarmModMark.Neutral)).ToList();

        // The mod lines show which ones; only the count goes here.
        var bad = marked.Count(x => x.Mark == FarmModMark.Avoid);
        if (bad > 0)
            problems.Add(bad == 1 ? Phrase.Of(PhraseKey.AvoidedMod) : Phrase.Of(PhraseKey.AvoidedMods, bad));
        if (want.Count > 0)
        {
            if (unidentified)
                problems.Add(Phrase.Of(PhraseKey.Unidentified));
            else
            {
                var hits = marked.Where(x => x.Mark == FarmModMark.Want).Select(x => x.Mod!.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                var need = part.Want switch
                {
                    FarmWant.All => want.Count,
                    FarmWant.AtLeast => Math.Min(part.WantCount, want.Count),
                    _ => 1,
                };
                if (hits < need)
                {
                    problems.Add(part.Want == FarmWant.Any ? Phrase.Of(PhraseKey.NoWantedMods) : Phrase.Of(PhraseKey.WantedModsCount, hits, need));
                    problems.AddRange(low);
                }
            }
        }
        return new FarmPartResult(part, problems, marked);
    }

    // "Monsters deal 21(20-24)% ..." -> "Monsters deal 21% ...".
    public static string ShownText(IReadOnlyList<string> lines) =>
        string.Join(" / ", lines.Select(l => Regex.Replace(l, @"\((-?[\d.]+)-(-?[\d.]+)\)", "")));
}
