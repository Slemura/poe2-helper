namespace PoeHelper.Domain.Crafting;

// For the annul chain only the class of each added mod matters (junk by kind, target by ladder),
// so tiers of one class are merged: a mod has hundreds of tiers, Greater Exaltation tens of thousands of pairs.
internal sealed class ExaltOutcomes(StepContext ctx)
{
    public IEnumerable<(double, IReadOnlyList<AffixMod>)>? OneMod(SlotState s, int min, AffixKind? only) =>
        ctx.AddOne(s, min, only)?.Dist.GroupBy(d => ClassKey(d.Mod))
            .Select(g => (g.Sum(d => d.P), (IReadOnlyList<AffixMod>)[g.First().Mod])).ToList();

    public IEnumerable<(double, IReadOnlyList<AffixMod>)>? TwoMods(SlotState s, int min, AffixKind? only = null)
    {
        if (ctx.AddOne(s, min, only) is not { } first)
            return null;
        var pairs = new Dictionary<string, (double P, AffixMod First, AffixMod? Second)>();
        void Add(string key, double p, AffixMod m1, AffixMod? m2)
        {
            var was = pairs.GetValueOrDefault(key, (0, m1, m2));
            pairs[key] = (was.P + p, was.First, was.Second);
        }
        foreach (var family in first.Dist.GroupBy(d => FamilyKey(d.Mod)))
        {
            var next = ctx.AddOne(s.With(family.First().Mod), min, only);
            var seconds = next?.Dist.GroupBy(d => ClassKey(d.Mod)).Select(g => (Key: g.Key, P: g.Sum(d => d.P), Mod: g.First().Mod)).ToList();
            foreach (var c1 in family.GroupBy(d => ClassKey(d.Mod)))
            {
                var p1 = c1.Sum(d => d.P);
                var m1 = c1.First().Mod;
                if (seconds == null)
                    Add(c1.Key, p1, m1, null);
                else
                    foreach (var c2 in seconds)
                        Add($"{c1.Key}|{c2.Key}", p1 * c2.P, m1, c2.Mod);
            }
        }
        return pairs.Values.Select(v => (v.P, v.Second == null ? (IReadOnlyList<AffixMod>)[v.First] : [v.First, v.Second])).ToList();
    }

    public double TwoModsHit(SlotState s, int min, AffixKind? only = null)
    {
        if (ctx.AddOne(s, min, only) is not { } first)
            return 0;
        double good = 0;
        var byFamily = new Dictionary<string, double>();
        foreach (var (m1, p1) in first.Dist)
        {
            if (ctx.Hit(m1))
            {
                good += p1;
                continue;
            }
            var familyKey = FamilyKey(m1);
            if (!byFamily.TryGetValue(familyKey, out var hit))
                byFamily[familyKey] = hit = ctx.AddOne(s.With(m1), min, only)?.Hit ?? 0;
            good += p1 * hit;
        }
        return good;
    }

    // Chance that the next `left` mods in a row all miss; states with the same families and slot counts are merged.
    public double Miss(SlotState s, int left, Dictionary<string, double> memo)
    {
        if (left == 0)
            return 1;
        var key = $"{left}|{s.Count(AffixKind.Prefix)}|{s.Count(AffixKind.Suffix)}|{string.Join(",", s.Families.Order(StringComparer.Ordinal))}";
        if (memo.TryGetValue(key, out var cached))
            return cached;
        var candidates = ctx.Candidates(s, 0, null);
        double total = candidates.Sum(m => m.Weight!.Value);
        double miss = 1;
        if (total > 0)
        {
            miss = 0;
            foreach (var group in candidates.GroupBy(m => (m.Kind, string.Join(",", m.Families))))
            {
                var notHit = group.Where(m => !ctx.Hit(m)).Sum(m => m.Weight!.Value);
                if (notHit > 0)
                    miss += notHit / total * Miss(s.With(group.First()), left - 1, memo);
            }
        }
        return memo[key] = miss;
    }

    private string ClassKey(AffixMod m) => ctx.Hit(m) ? "H" + m.LadderKey : m.Kind == AffixKind.Prefix ? "JP" : "JS";

    private static string FamilyKey(AffixMod m) => $"{m.Kind}|{string.Join(",", m.Families)}";
}
