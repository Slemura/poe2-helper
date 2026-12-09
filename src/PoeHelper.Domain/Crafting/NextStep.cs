namespace PoeHelper.Domain.Crafting;

// Odds of one currency action on a PoE 2 item from poe2db weights. Minimum modifier levels follow the poe2db currency
// pages (checked 2026-12-07): Exalted/Chaos/Regal Greater 35, Perfect 50; Augmentation/Transmutation Greater 44, Perfect 70.
public static class NextStep
{
    public const string KindLoop = MissLoops.KindLoop;
    public static readonly Phrase NoSlots = AddSteps.NoSlots;

    private static readonly (int Tier, int Min)[] RareOrbLevels = [(0, 0), (1, 35), (2, 50)];
    private static readonly (int Tier, int Min)[] MagicOrbLevels = [(0, 0), (1, 44), (2, 70)];

    // essenceOnly: only Perfect Essences on a rare item (risky essence plans evaluate many filled copies).
    public static IReadOnlyList<StepResult> Evaluate(CraftAnalysis analysis, CraftTarget target, bool chaosOnly = false, bool essenceOnly = false)
    {
        if (analysis.Item.Corrupted)
            return [];
        var ctx = new StepContext(analysis, target);
        var loops = new MissLoops(ctx);
        var adds = new AddSteps(ctx, loops, new ExaltOutcomes(ctx));
        var removals = new RemovalSteps(ctx);
        if (ctx.Item.Rarity == "Rare" && chaosOnly)
            return removals.ChaosTiers(RareOrbLevels).ToList();
        if (ctx.Item.Rarity == "Rare" && essenceOnly)
            return WithoutUselessOmens(new EssenceSteps(ctx).ForRare().ToList());

        var results = ctx.Item.Rarity switch
        {
            "Normal" => Normal(ctx, adds),
            "Magic" => Magic(ctx, adds),
            "Rare" => Rare(ctx, adds, removals, loops),
            _ => [],
        };
        results.AddRange(new ChaosStrategy(ctx).Evaluate());
        if (DivineStep(analysis, target) is { } divine)
            results.Add(divine);
        return WithoutUselessOmens(results);
    }

    public static int Reached(CraftAnalysis analysis, CraftTarget target) => ReachedLadders(analysis, target).Count;

    public static IReadOnlySet<string> ReachedLadders(CraftAnalysis analysis, CraftTarget target)
    {
        var ilvl = analysis.Item.ItemLevel > 0 ? analysis.Item.ItemLevel : 100;
        var hit = new TargetHit(analysis.Pool, ilvl, target);
        return analysis.Mods
            .Where(i => i.Match != null && (i.Mod.Origin != ModOrigin.Desecrated || target.CountsDesecrated(i.Match.LadderKey)) && hit.Matches(i.Match))
            .Select(i => i.Match!.LadderKey).ToHashSet();
    }

    private static List<StepResult> Normal(StepContext ctx, AddSteps adds)
    {
        var results = new List<StepResult>();
        var normal = ctx.State;
        ctx.State = normal with { MaxPrefixes = 1, MaxSuffixes = 1 };
        foreach (var (tier, min) in MagicOrbLevels)
        {
            var name = CraftCurrencies.Tiered("Orb of Transmutation", tier);
            results.Add(adds.Add(name, [name], min, null, rarity: "Magic"));
        }
        ctx.State = normal;
        foreach (var combo in Computed(ComboCurrency.Alchemy))
            results.Add(combo.Side is { } side ? adds.AlchemyFill(side) : adds.Alchemy());
        return results;
    }

    private static List<StepResult> Magic(StepContext ctx, AddSteps adds)
    {
        var results = new List<StepResult>();
        foreach (var (tier, min) in MagicOrbLevels)
        {
            var name = CraftCurrencies.Tiered("Orb of Augmentation", tier);
            results.Add(adds.Add(name, [name], min, null, ctx.FreeKinds > 0 ? null : Phrase.Of(PhraseKey.MagicHasTwoMods)));
        }
        results.AddRange(new EssenceSteps(ctx).ForMagic());
        var magic = ctx.State;
        foreach (var (tier, min) in RareOrbLevels)
        {
            var name = CraftCurrencies.Tiered("Regal Orb", tier);
            ctx.State = magic with { MaxPrefixes = 3, MaxSuffixes = 3 };
            foreach (var combo in Computed(ComboCurrency.Regal))
                results.Add(combo.Has(OmenRole.Pool)
                    ? adds.Homogenising(combo.Label(name), combo.Currencies(name), min, rarity: "Rare", only: combo.Side)
                    : adds.Add(combo.Label(name), combo.Currencies(name), min, combo.Side, rarity: "Rare"));
            ctx.State = magic;
        }
        return results;
    }

    private static List<StepResult> Rare(StepContext ctx, AddSteps adds, RemovalSteps removals, MissLoops loops)
    {
        var results = new List<StepResult>();
        var noSlot = ctx.FreeKinds == 0 ? NoSlots : null;
        foreach (var (tier, min) in RareOrbLevels)
        {
            var name = CraftCurrencies.Tiered("Exalted Orb", tier);
            foreach (var combo in Computed(ComboCurrency.Exalted))
            {
                var (label, currencies) = (combo.Label(name), combo.Currencies(name));
                results.Add(combo.Has(OmenRole.Pool) ? adds.Homogenising(label, currencies, min, noSlot, only: combo.Side)
                    : combo.Has(OmenRole.Count) ? adds.GreaterExaltation(label, currencies, min, combo.Side)
                    : adds.Add(label, currencies, min, combo.Side, noSlot));
            }
        }
        results.AddRange(removals.ChaosTiers(RareOrbLevels));
        results.AddRange(removals.OmenChaosAndAnnulments());
        results.Add(removals.Fracture());
        results.AddRange(new EssenceSteps(ctx).ForRare());
        results.AddRange(new DesecrateSteps(ctx, loops).Evaluate());
        return results;
    }

    private static StepResult? DivineStep(CraftAnalysis analysis, CraftTarget target) =>
        DivineOdds.Odds(analysis, target) is not { } divine
            ? null
            : new StepResult("Divine Orb", ["Divine Orb"], divine.Chance, 0, StepGoal.TargetValues,
                divine.Met ? Phrase.Of(PhraseKey.TargetValuesMet)
                : divine.Chance <= 0 ? Phrase.Of(PhraseKey.ThresholdAboveTier) : null,
                [], true, Spec: new StepSpec(StepAction.Divine));

    internal static IEnumerable<CraftCombo> Computed(ComboCurrency currency) => CraftCombos.For(currency).Where(c => c.Computed);

    // An omen variant is dropped when it changes nothing (same odds as the plain action) or is not applicable.
    private static List<StepResult> WithoutUselessOmens(List<StepResult> results)
    {
        var byLabel = results.GroupBy(r => r.Label).ToDictionary(g => g.Key, g => g.First());
        return results.Where(r =>
        {
            var plus = r.Label.Literal?.IndexOf(" + ", StringComparison.Ordinal) ?? -1;
            if (plus < 0)
                return true;
            if (r.Unavailable != null)
                return false;
            // Homogenising draws from other mods than the plain orb: the same odds are a coincidence.
            if (r.Spec?.SameType == true)
                return true;
            // An omen that changes how many mods go (Greater Annulment) is not the same action even at the same odds.
            return !(byLabel.TryGetValue(r.Label.Literal![..plus], out var plain) && plain.Unavailable == null
                     && Math.Abs(plain.Good - r.Good) < 1e-9 && Math.Abs(plain.Risk - r.Risk) < 1e-9 && plain.Spec?.Count == r.Spec?.Count);
        }).ToList();
    }
}
