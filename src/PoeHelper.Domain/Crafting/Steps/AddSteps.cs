namespace PoeHelper.Domain.Crafting;

internal sealed class AddSteps(StepContext ctx, MissLoops loops, ExaltOutcomes exalts)
{
    public static readonly Phrase NoSlots = Phrase.Of(PhraseKey.NoFreeSlots);

    public StepResult Add(Phrase label, string[] currencies, int minLevel, AffixKind? only, Phrase? unavailable = null, string? rarity = null)
    {
        var item = ctx.Item;
        if (unavailable != null)
        {
            // A full rare can still be planned as "annul, then try" (GoalPlan).
            var full = unavailable == NoSlots && only == null && item.Rarity == "Rare" && ctx.Mods.Any(m => !m.Fractured)
                ? MissLoopsFor(currencies, minLevel, only, 0)
                : null;
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, unavailable, [], false,
                Spec: full is { Count: > 0 } ? new StepSpec(StepAction.Add, minLevel, only, Rarity: rarity) : null, Loops: full);
        }
        if (ctx.AddOne(ctx.State, minLevel, only) is not { } r)
        {
            var why = only != null && !ctx.State.Free(only.Value)
                ? Phrase.Of(only == AffixKind.Prefix ? PhraseKey.NoFreePrefix : PhraseKey.NoFreeSuffix)
                : minLevel > 0 ? Phrase.Of(PhraseKey.NoModsOfLevel, minLevel, ctx.Ilvl) : Phrase.Of(PhraseKey.NoSuitableMods);
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, why, [], false);
        }
        var missTakesSlot = item.Rarity == "Rare" || (item.Rarity == "Magic" && rarity == null);
        return new StepResult(label, currencies, r.Hit, 0, StepGoal.Target, null, ctx.Top(r.Dist), false,
            Spec: new StepSpec(StepAction.Add, minLevel, only, Rarity: rarity),
            Loops: missTakesSlot ? MissLoopsFor(currencies, minLevel, only, 1) : null);
    }

    // Homogenising Exaltation / Coronation: the added mod shares a tag with a mod already on the item.
    // only: with Sinistral/Dextral Exaltation or Coronation the mod also goes to that side.
    public StepResult Homogenising(Phrase label, string[] currencies, int minLevel, Phrase? unavailable = null, string? rarity = null,
        AffixKind? only = null)
    {
        if (unavailable != null)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, unavailable, [], false);
        var tags = CraftSim.SameTypeTags(ctx.Analysis);
        if (only != null && !ctx.State.Free(only.Value))
            return new StepResult(label, currencies, 0, 0, StepGoal.Target,
                Phrase.Of(only == AffixKind.Prefix ? PhraseKey.NoFreePrefix : PhraseKey.NoFreeSuffix), [], false);
        if (ctx.AddOne(ctx.State, minLevel, only, allow: m => m.Tags.Any(tags.Contains)) is not { } r)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.NoSameTypeMods), [], false);
        return new StepResult(label, currencies, r.Hit, 0, StepGoal.Target, null, ctx.Top(r.Dist), false,
            Spec: new StepSpec(StepAction.Add, minLevel, only, Rarity: rarity, SameType: true));
    }

    // Sinistral / Dextral Alchemy: the most mods of that kind. Odds by simulation (the order of kinds is fixed).
    public StepResult AlchemyFill(AffixKind kind)
    {
        var omen = kind == AffixKind.Prefix ? "Omen of Sinistral Alchemy" : "Omen of Dextral Alchemy";
        var label = $"Orb of Alchemy + {(kind == AffixKind.Prefix ? "Sinistral" : "Dextral")} Alchemy";
        string[] currencies = ["Orb of Alchemy", omen];
        var spec = new StepSpec(StepAction.Add, Count: 4, Rarity: "Rare", Fill: kind);
        const int runs = 300;
        var rng = new Random(17);
        var reached = NextStep.Reached(ctx.Analysis, ctx.Target);
        var hits = 0;
        for (var i = 0; i < runs; i++)
            if (NextStep.Reached(CraftAnalysis.Create(CraftSim.Apply(ctx.Analysis, spec, rng).Item, ctx.Pool), ctx.Target) > reached)
                hits++;
        return new StepResult(label, currencies, hits / (double)runs, 0, StepGoal.Target, null, [], false, Approximate: true, Spec: spec);
    }

    // Greater Exaltation: two mods; with Sinistral/Dextral Exaltation both go to that side.
    public StepResult GreaterExaltation(Phrase label, string[] currencies, int min, AffixKind? only)
    {
        var state = ctx.State;
        int FreeOf(AffixKind kind) => (kind == AffixKind.Prefix ? ctx.MaxPrefixes : ctx.MaxSuffixes) - state.Count(kind);
        var freeSlots = only is { } side ? FreeOf(side) : FreeOf(AffixKind.Prefix) + FreeOf(AffixKind.Suffix);
        if (freeSlots < 2)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.NeedTwoFreeSlots), [], false);
        if (ctx.AddOne(state, min, only) is not { } first)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.NoSuitableMods), [], false);
        var good = exalts.TwoModsHit(state, min, only);
        var outcomes = ctx.Memo($"two|{min}|{only}", s => exalts.TwoMods(s, min, only));
        return new StepResult(label, currencies, good, 0, StepGoal.Target, null, ctx.Top(first.Dist), false,
            Spec: new StepSpec(StepAction.Add, min, only, Count: 2),
            Loops: StepContext.Loops(loops.Annul(currencies, outcomes, loops.AnnulRisk(2)), loops.ByKind(currencies, outcomes, only)));
    }

    public StepResult Alchemy()
    {
        var (rarePrefixes, rareSuffixes) = CraftAnalysis.Slots(ctx.Item with { Rarity = "Rare" });
        var empty = new SlotState([], rarePrefixes, rareSuffixes);
        if (ctx.Candidates(empty, 0, null).Count == 0)
            return new StepResult("Orb of Alchemy", ["Orb of Alchemy"], 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.NoSuitableMods), [], false);
        // 1 - miss: a target Alchemy cannot roll (essence, desecrated) leaves a float residue instead of 0.
        var good = Math.Max(0, 1 - exalts.Miss(empty, 4, []));
        if (good < 1e-9)
            good = 0;
        return new StepResult("Orb of Alchemy", ["Orb of Alchemy"], good, 0, StepGoal.Target, null, [], false,
            Spec: new StepSpec(StepAction.Add, Count: 4, Rarity: "Rare"));
    }

    private IReadOnlyList<MissLoop> MissLoopsFor(string[] currencies, int minLevel, AffixKind? only, int added)
    {
        var outcomes = ctx.Memo($"one|{minLevel}|{only}", s => exalts.OneMod(s, minLevel, only));
        return StepContext.Loops(loops.Annul(currencies, outcomes, loops.AnnulRisk(added)), loops.ByKind(currencies, outcomes, only));
    }
}
