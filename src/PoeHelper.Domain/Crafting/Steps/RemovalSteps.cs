namespace PoeHelper.Domain.Crafting;

internal sealed class RemovalSteps(StepContext ctx)
{
    public StepResult Chaos(Phrase label, string[] currencies, int min, List<PresentMod> removable, RemoveRule rule)
    {
        if (removable.Count == 0)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.NothingToRemove), [], true);
        // Replacing a removed target with another one does not add a target.
        double good = 0, risk = 0;
        var dist = new List<(AffixMod Mod, double P)>();
        foreach (var r in removable)
        {
            var pr = 1.0 / removable.Count;
            if (ctx.IsTarget(r))
                risk += pr;
            if (ctx.AddOne(ctx.State.Without(r), min, null) is { } add)
            {
                if (!ctx.IsTarget(r))
                    good += pr * add.Hit;
                dist.AddRange(add.Dist.Select(d => (d.Mod, d.P * pr)));
            }
        }
        if (dist.Count == 0)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target,
                min > 0 ? Phrase.Of(PhraseKey.NoModsOfLevel, min, ctx.Ilvl) : Phrase.Of(PhraseKey.NoSuitableMods), [], true);
        if (removable.All(ctx.IsTarget))
            return new StepResult(label, currencies, 0, risk, StepGoal.Target,
                removable.Count == 1 ? Phrase.Of(PhraseKey.RemovesOnlyTarget)
                    : Phrase.Of(PhraseKey.RemovesATarget), ctx.Top(dist), true);
        return new StepResult(label, currencies, good, risk, StepGoal.Target, null, ctx.Top(dist), true,
            Spec: new StepSpec(StepAction.Chaos, min, Remove: rule));
    }

    public StepResult Annul(Phrase label, string[] currencies, List<PresentMod> removable, RemoveRule rule)
    {
        if (removable.Count == 0)
            return new StepResult(label, currencies, 0, 0, StepGoal.RemoveExtra, Phrase.Of(PhraseKey.NothingToRemove), [], false);
        var risk = removable.Count(ctx.IsTarget) / (double)removable.Count;
        return new StepResult(label, currencies, 1 - risk, risk, StepGoal.RemoveExtra, null, [], false,
            Spec: new StepSpec(StepAction.Annul, Remove: rule));
    }

    // Omen of Greater Annulment: two random mods go (of one side with Sinistral/Dextral Annulment); the risk is that either is a target.
    private StepResult GreaterAnnul(Phrase label, string[] currencies, List<PresentMod> removable, RemoveRule rule)
    {
        if (removable.Count < 2)
            return new StepResult(label, currencies, 0, 0, StepGoal.RemoveExtra, Phrase.Of(PhraseKey.NeedTwoRemovable), [], false);
        double n = removable.Count, junk = removable.Count(r => !ctx.IsTarget(r));
        var safe = junk * (junk - 1) / (n * (n - 1));
        return new StepResult(label, currencies, safe, 1 - safe, StepGoal.RemoveExtra, null, [], false,
            Spec: new StepSpec(StepAction.Annul, Count: 2, Remove: rule));
    }

    public StepResult Fracture()
    {
        string[] currencies = ["Fracturing Orb"];
        var mods = ctx.Mods;
        if (mods.Any(m => m.Fractured))
            return new StepResult("Fracturing Orb", currencies, 0, 0, StepGoal.FixTarget, Phrase.Of(PhraseKey.AlreadyFractured), [], false);
        if (mods.Count < 4)
            return new StepResult("Fracturing Orb", currencies, 0, 0, StepGoal.FixTarget, Phrase.Of(PhraseKey.NeedFourMods), [], false);
        var good = mods.Count(ctx.IsTarget) / (double)mods.Count;
        return new StepResult("Fracturing Orb", currencies, good, 0, StepGoal.FixTarget, null, [], false,
            Spec: new StepSpec(StepAction.Fracture));
    }

    public IEnumerable<StepResult> ChaosTiers((int Tier, int Min)[] levels)
    {
        foreach (var (tier, min) in levels)
        {
            var name = CraftCurrencies.Tiered("Chaos Orb", tier);
            yield return Chaos(name, [name], min, ctx.Removable, RemoveRule.Any);
        }
    }

    // Chaos Orb with omens (the plain tiers are ChaosTiers) and every Orb of Annulment combination.
    public IEnumerable<StepResult> OmenChaosAndAnnulments()
    {
        var removable = ctx.Removable;
        (List<PresentMod> Mods, RemoveRule Rule) Pick(CraftCombo combo)
        {
            if (combo.Has(OmenRole.Which))
                return combo.Currency == ComboCurrency.Chaos
                    ? (removable.Count == 0 ? [] : removable.Where(m => m.Level == removable.Min(x => x.Level)).ToList(), RemoveRule.Lowest)
                    : (removable.Where(m => m.Desecrated).ToList(), RemoveRule.Desecrated);
            return combo.Side switch
            {
                AffixKind.Prefix => (removable.Where(m => m.Kind == AffixKind.Prefix).ToList(), RemoveRule.Prefix),
                AffixKind.Suffix => (removable.Where(m => m.Kind == AffixKind.Suffix).ToList(), RemoveRule.Suffix),
                _ => (removable, RemoveRule.Any),
            };
        }
        foreach (var combo in NextStep.Computed(ComboCurrency.Chaos).Where(c => c.Omens.Count > 0))
        {
            var (mods, rule) = Pick(combo);
            yield return Chaos(combo.Label("Chaos Orb"), combo.Currencies("Chaos Orb"), 0, mods, rule);
        }
        foreach (var combo in NextStep.Computed(ComboCurrency.Annulment))
        {
            var (mods, rule) = Pick(combo);
            var (label, currencies) = (combo.Label("Orb of Annulment"), combo.Currencies("Orb of Annulment"));
            yield return combo.Has(OmenRole.Count) ? GreaterAnnul(label, currencies, mods, rule) : Annul(label, currencies, mods, rule);
        }
    }
}
