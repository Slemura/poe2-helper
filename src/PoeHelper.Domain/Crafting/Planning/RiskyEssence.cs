namespace PoeHelper.Domain.Crafting;

// Perfect Essence or alloy that may remove a collected target (the removed mod is random): the essence mod always lands, so one
// attempt per stage and cost = fill + essence + Risk x recovery. Recovery is priced on the item the essence leaves, per
// target it can remove: when one of them cannot come back safely (its slots are full), the variant is dropped. Junk of
// the removed kind dilutes the risk, hence "1-2 Exalted Orb + Sinistral/Dextral Exaltation first" variants for a
// Crystallisation omen (a plain fill could take the slot the essence needs). Recoveries are priced once per item and target.
internal static class RiskyEssence
{
    private const int FillSamples = 3;
    private const int EssenceSamples = 8;
    private const int MaxFill = 2;

    public static IEnumerable<PlanChoice> Choices(CraftAnalysis current, CraftTarget stageTarget, CraftTarget full,
        IReadOnlyList<StepResult> results, Func<string, double?> price)
    {
        if (price("Exalted Orb") is not { } exalted)
            yield break;
        var item = current.Item;
        var (maxPrefixes, maxSuffixes) = CraftAnalysis.Slots(item);
        var rng = new Random(item.Mods.Count * 37 + stageTarget.Ladders.Count);
        var backs = new Dictionary<string, PlanChoice?>();
        var replacing = current.Pool.Essence.Where(e => e.PerfectEssence).Select(e => e.Name).ToHashSet();
        var essences = results.Where(r => r.Currencies.Count > 0 && replacing.Contains(r.Currencies[0])).ToList();
        // A Crystallisation variant with the same odds as the plain essence is dropped from the results (all of that kind are
        // targets now), yet junk of that kind added first is what dilutes the risk: offer it for the fills.
        var synthetic = essences.Where(r => r.Currencies.Count == 1).SelectMany(r => new[] { ("Sinistral", AffixKind.Prefix), ("Dextral", AffixKind.Suffix) }
                .Select(o => r with { Label = $"{r.Label.Literal} + {o.Item1} Crystallisation", Currencies = [r.Currencies[0], $"Omen of {o.Item1} Crystallisation"] }))
            .Where(v => !essences.Any(e => e.Label.Equals(v.Label))).ToList();
        foreach (var r in essences.Concat(synthetic))
        {
            var label = r.Label.Literal ?? "";
            var kind = r.Currencies.Contains("Omen of Dextral Crystallisation") ? AffixKind.Suffix
                : r.Currencies.Contains("Omen of Sinistral Crystallisation") ? AffixKind.Prefix : (AffixKind?)null;
            var omen = FillCurrencies(kind).Skip(1).FirstOrDefault();
            var free = kind switch
            {
                AffixKind.Prefix => maxPrefixes - current.Prefixes,
                AffixKind.Suffix => maxSuffixes - current.Suffixes,
                _ => maxPrefixes + maxSuffixes - item.Mods.Count,
            };
            if (PlanChoices.Sum(r.Currencies.Select(c => (c, 1.0)), price) is not { } essence || (omen != null && price(omen) == null))
                continue;
            var each = exalted + (omen != null ? price(omen)!.Value : 0);
            for (var fill = synthetic.Contains(r) ? 1 : 0; fill <= (kind == null ? 0 : Math.Min(MaxFill, free)); fill++)
            {
                if (Filled(current, stageTarget, r, label, kind, fill, rng) is not var (risk, step, sample) ||
                    Back(sample, step, stageTarget, full, price, rng, backs) is not var (back, backExpected))
                    continue;
                List<(string, double)> expected = [("Exalted Orb", fill), .. r.Currencies.Select(c => (c, 1.0)),
                    .. backExpected.Select(x => (x.Currency, x.Count * risk))];
                if (omen != null)
                    expected.Add((omen, fill));
                Phrase name = fill == 0 ? label
                    : omen != null ? Phrase.Of(PhraseKey.FillKindThen, fill, omen, label)
                    : Phrase.Of(PhraseKey.FillThen, item.Mods.Count + fill, label);
                yield return new PlanChoice(step with { Label = name, Good = 1, Risk = 0 }, StagePolicy.RiskyOnce,
                    expected.Where(x => x.Item2 > 0).GroupBy(x => x.Item1).Select(g => (g.Key, g.Sum(x => x.Item2))).ToList(),
                    fill * each + essence + risk * back, item.Mods.Count + fill, risk, kind);
            }
        }
    }

    public static string[] FillCurrencies(AffixKind? kind) => kind switch
    {
        AffixKind.Prefix => ["Exalted Orb", "Omen of Sinistral Exaltation"],
        AffixKind.Suffix => ["Exalted Orb", "Omen of Dextral Exaltation"],
        _ => ["Exalted Orb"],
    };

    // Average risk over random fills, with one filled item to price the recovery on. Null when the essence does not apply
    // after this fill or cannot remove a target (a safe choice covers that).
    private static (double Risk, StepResult Step, CraftAnalysis Sample)? Filled(CraftAnalysis current, CraftTarget stageTarget, StepResult r,
        string label, AffixKind? kind, int fill, Random rng)
    {
        if (fill == 0)
            return r.Unavailable == null && r.Spec != null && r.Risk > 1e-9 ? (r.Risk, r, current) : null;
        double sum = 0;
        (StepResult Step, CraftAnalysis Item)? first = null;
        for (var k = 0; k < FillSamples; k++)
        {
            var filled = current.Item;
            for (var j = 0; j < fill; j++)
            {
                var added = CraftSim.Apply(CraftAnalysis.Create(filled, current.Pool), new StepSpec(StepAction.Add, Only: kind), rng).Item;
                if (added.Mods.Count == filled.Mods.Count)
                    return null;
                filled = added;
            }
            var analysis = CraftAnalysis.Create(filled, current.Pool);
            var step = NextStep.Evaluate(analysis, stageTarget, essenceOnly: true).FirstOrDefault(s => s.Label.Literal == label);
            if (step is not { Unavailable: null, Spec: not null })
                return null;
            first ??= (step, analysis);
            sum += step.Risk;
        }
        return sum <= 1e-9 ? null : (sum / FillSamples, first!.Value.Step, first.Value.Item);
    }

    // Recovery per target the essence removes, averaged over sampled outcomes; null when one of them has no safe way back.
    private static (double Cost, List<(string Currency, double Count)> Expected)? Back(CraftAnalysis item, StepResult step,
        CraftTarget stageTarget, CraftTarget full, Func<string, double?> price, Random rng, Dictionary<string, PlanChoice?> backs)
    {
        var had = NextStep.ReachedLadders(item, stageTarget);
        var byLost = new Dictionary<string, (CraftAnalysis After, int N)>();
        for (var k = 0; k < EssenceSamples; k++)
        {
            var after = CraftAnalysis.Create(CraftSim.Apply(item, step.Spec!, rng).Item, item.Pool);
            if (had.Except(NextStep.ReachedLadders(after, stageTarget)).FirstOrDefault() is { } lost)
                byLost[lost] = (byLost.TryGetValue(lost, out var seen) ? seen.After : after, seen.N + 1);
        }
        var total = byLost.Values.Sum(x => x.N);
        if (total == 0)
            return null;
        double cost = 0;
        var expected = new List<(string, double)>();
        foreach (var (lost, (after, n)) in byLost)
        {
            var key = $"{lost}#{string.Join("|", after.Item.Mods.Select(m => $"{m.Origin}{m.Kind}{m.Name ?? string.Join("/", m.Lines)}"))}";
            if (!backs.TryGetValue(key, out var back))
                backs[key] = back = PlanChoices.ForStage(after, full, new HashSet<string> { lost }, price, out _, risky: false, depth: PlanChoices.MaxDepth);
            if (back is not { Cost: { } c })
                return null;
            cost += c * n / total;
            expected.AddRange(back.Expected.Select(x => (x.Currency, x.Count * n / total)));
        }
        return (cost, expected);
    }
}
