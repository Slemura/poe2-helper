namespace PoeHelper.Domain.Crafting;

internal sealed class EssenceSteps(StepContext ctx)
{
    private readonly List<AffixMod> _hits = ctx.Pool.Essence
        .Where(e => ctx.Hit(ctx.AsNormal(e)))
        .OrderBy(e => e.Level).ToList();

    private Phrase CraftedLimit => Phrase.Of(PhraseKey.CraftedLimit, ctx.Item.MaxCrafted);

    public IEnumerable<StepResult> ForMagic() => _hits.Where(e => !e.PerfectEssence).Select(Magic);

    public IEnumerable<StepResult> ForRare()
    {
        var removable = ctx.Removable;
        foreach (var essence in _hits.Where(e => e.PerfectEssence))
            foreach (var combo in NextStep.Computed(ComboCurrency.PerfectEssence))
            {
                var (mods, rule) = combo.Side switch
                {
                    AffixKind.Prefix => (removable.Where(m => m.Kind == AffixKind.Prefix).ToList(), RemoveRule.Prefix),
                    AffixKind.Suffix => (removable.Where(m => m.Kind == AffixKind.Suffix).ToList(), RemoveRule.Suffix),
                    _ => (removable, RemoveRule.Any),
                };
                yield return Perfect(essence, combo.Label(essence.Name), combo.Currencies(essence.Name), mods, rule);
            }
    }

    private StepResult Magic(AffixMod essence)
    {
        List<(string, double)> outcome = [(ctx.AsNormal(essence).Text, 1)];
        if (essence.SharesFamily(ctx.State.Families))
            return new StepResult(essence.Name, [essence.Name], 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.EssenceFamilyTaken), outcome, false);
        if (ctx.Item.CraftedFull)
            return new StepResult(essence.Name, [essence.Name], 0, 0, StepGoal.Target, CraftedLimit, outcome, false);
        return new StepResult(essence.Name, [essence.Name], 1, 0, StepGoal.Target, null, outcome, false,
            Spec: new StepSpec(StepAction.Essence, Rarity: "Rare", Essence: essence));
    }

    private StepResult Perfect(AffixMod essence, Phrase label, string[] currencies, List<PresentMod> removable, RemoveRule rule)
    {
        List<(string, double)> outcome = [(ctx.AsNormal(essence).Text, 1)];
        if (ctx.Item.CraftedFull)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, CraftedLimit, outcome, false);
        var valid = removable.Where(r => ctx.State.Without(r) is var s && s.Free(essence.Kind) && !essence.SharesFamily(s.Families)).ToList();
        if (valid.Count == 0)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target,
                Phrase.Of(removable.Count == 0 ? PhraseKey.NothingToRemove : PhraseKey.EssenceWontFit), outcome, false);
        var risk = valid.Count(ctx.IsTarget) / (double)valid.Count;
        return new StepResult(label, currencies, 1 - risk, risk, StepGoal.Target, null, outcome, false,
            Spec: new StepSpec(StepAction.Essence, Remove: rule, Essence: essence));
    }
}
