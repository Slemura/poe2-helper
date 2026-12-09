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
        results.Add(adds.Alchemy());
        results.Add(adds.AlchemyFill(AffixKind.Prefix));
        results.Add(adds.AlchemyFill(AffixKind.Suffix));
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
            results.Add(adds.Add(name, [name], min, null, rarity: "Rare"));
            results.Add(adds.Add($"{name} + Sinistral Coronation", [name, "Omen of Sinistral Coronation"], min, AffixKind.Prefix, rarity: "Rare"));
            results.Add(adds.Add($"{name} + Dextral Coronation", [name, "Omen of Dextral Coronation"], min, AffixKind.Suffix, rarity: "Rare"));
            foreach (var (side, kind) in Sides)
                results.Add(adds.Homogenising($"{name} + Homogenising Coronation{side.Label("Coronation")}",
                    [name, "Omen of Homogenising Coronation", .. side.Omen("Coronation")], min, rarity: "Rare", only: kind));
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
            results.Add(adds.Add(name, [name], min, null, noSlot));
            results.Add(adds.Add($"{name} + Sinistral Exaltation", [name, "Omen of Sinistral Exaltation"], min, AffixKind.Prefix, noSlot));
            results.Add(adds.Add($"{name} + Dextral Exaltation", [name, "Omen of Dextral Exaltation"], min, AffixKind.Suffix, noSlot));
            results.Add(adds.GreaterExaltation(name, min));
            foreach (var (side, kind) in Sides)
                results.Add(adds.Homogenising($"{name} + Homogenising Exaltation{side.Label("Exaltation")}",
                    [name, "Omen of Homogenising Exaltation", .. side.Omen("Exaltation")], min, noSlot, only: kind));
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

    // An omen variant is dropped when it changes nothing (same odds as the plain action) or is not applicable.
    // Homogenising alone, or with the Sinistral / Dextral omen of the same orb.
    private sealed record Side(string? Name)
    {
        public string Label(string of) => Name == null ? "" : $" + {Name} {of}";
        public string[] Omen(string of) => Name == null ? [] : [$"Omen of {Name} {of}"];
    }

    private static readonly (Side Side, AffixKind? Kind)[] Sides =
    [
        (new Side(null), null),
        (new Side("Sinistral"), AffixKind.Prefix),
        (new Side("Dextral"), AffixKind.Suffix),
    ];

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
