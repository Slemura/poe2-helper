namespace PoeHelper.Domain.Crafting;

// Targets are still ahead, but junk takes the slots of their kind (a fractured mod's companions, a Greater Exaltation
// leftover): Orb of Annulment + Sinistral/Dextral Annulment until that kind has a free slot for each of them (FillTo).
// An Annulment that strips a collected target brings it back the usual safe way and goes on. Offered as soon as junk takes
// a needed slot: early, while no collected target of that kind can be stripped, it costs one Annulment a slot; later the
// risk of stripping one is priced in, and the search picks the cheaper moment.
public static class ClearSlot
{
    public static Phrase Goal(AffixKind kind) => Phrase.Of(kind == AffixKind.Prefix ? PhraseKey.ClearPrefixGoal : PhraseKey.ClearSuffixGoal);

    public static string Omen(AffixKind kind) => kind == AffixKind.Prefix ? "Omen of Sinistral Annulment" : "Omen of Dextral Annulment";

    public static AffixKind? KindOf(CraftAnalysis current, TargetGroup g) =>
        PlanTargets.TargetSources(current.Pool).Where(m => g.Ladders.Contains(m.LadderKey)).Select(m => (AffixKind?)m.Kind).FirstOrDefault();

    // How many free slots of the kind the open targets need, when junk takes some of them; 0 when nothing is to be cleared.
    public static int Need(CraftAnalysis current, CraftTarget target, IEnumerable<TargetGroup> open, AffixKind kind)
    {
        var free = Free(current, kind);
        var wanted = open.Count(g => KindOf(current, g) == kind);
        var kept = NextStep.ReachedLadders(current, target);
        var junk = current.Mods.Count(m => m.Mod.Kind == kind && m.Mod.Origin != ModOrigin.Fractured &&
                                           (m.Match == null || !kept.Contains(m.Match.LadderKey)));
        return current.Item.Rarity == "Rare" && wanted > free && junk > 0 ? Math.Min(wanted, free + junk) : 0;
    }

    // Slot discipline: slots of the kind that junk takes from the targets still ahead and that cannot be freed without risking
    // a collected target (an Annulment of that kind may hit it). spare: a target the coming fracture will fix, not at risk.
    // Junk that can be cleared safely (only fractured targets or none of that kind) is not counted: one Annulment frees it.
    public static int Blocked(CraftAnalysis item, CraftTarget target, IEnumerable<TargetGroup> groups, AffixKind kind, string? spare = null)
    {
        var reached = NextStep.ReachedLadders(item, target);
        var later = groups.Where(g => !g.Ladders.Overlaps(reached)).ToList();
        var need = Need(item, target, later, kind);
        if (need == 0)
            return 0;
        var atRisk = item.Mods.Any(m => m.Mod.Kind == kind && m.Mod.Origin != ModOrigin.Fractured && m.Match != null &&
                                        m.Match.LadderKey != spare && reached.Contains(m.Match.LadderKey));
        return atRisk ? need : 0;
    }

    public static int Free(CraftAnalysis current, AffixKind kind) =>
        (kind == AffixKind.Prefix ? current.MaxPrefixes : current.MaxSuffixes) - current.Mods.Count(m => m.Mod.Kind == kind);

    // need: free slots of the kind to end with. Null when it has them already or nothing but collected targets to remove.
    public static PlanChoice? Choice(CraftAnalysis current, CraftTarget target, AffixKind kind, Func<string, double?> price, int need = 1)
    {
        var missing = need - Free(current, kind);
        if (current.Item.Rarity != "Rare" || missing <= 0)
            return null;
        var kept = NextStep.ReachedLadders(current, target);
        var removable = current.Mods.Select((m, i) => (m, i)).Where(x => x.m.Mod.Kind == kind && x.m.Mod.Origin != ModOrigin.Fractured).ToList();
        var targets = removable.Where(x => x.m.Match != null && kept.Contains(x.m.Match.LadderKey)).ToList();
        if (removable.Count == targets.Count || PlanChoices.Sum([("Orb of Annulment", 1), (Omen(kind), 1)], price) is not { } each)
            return null;
        var risk = (double)targets.Count / removable.Count;
        double back = 0;
        IReadOnlyList<(string Currency, double Count)> backExpected = [];
        if (targets.Count > 0)
        {
            // Priced on one stripped target: the item it leaves has the freed slot for it.
            var lost = targets[0];
            var without = CraftAnalysis.Create(current.Item with { Mods = current.Item.Mods.Where((_, i) => i != lost.i).ToList() }, current.Pool);
            if (PlanChoices.ForStage(without, target, new HashSet<string> { lost.m.Match!.LadderKey }, price, out _, risky: false, depth: PlanChoices.MaxDepth) is not { Cost: { } c } b)
                return null;
            (back, backExpected) = (c, b.Expected);
        }
        // A stripped target comes back into the freed slot, so every attempt frees one with chance 1 - risk.
        var tries = missing / (1 - risk);
        // No target on the item can be stripped (fractured or none yet): a plain Annulment, as after a fracture, removes junk of
        // either kind and frees one of this kind as often as this kind has junk among all of it, with no omen to buy.
        var all = current.Mods.Count(m => m.Mod.Origin != ModOrigin.Fractured);
        var anyTarget = current.Mods.Any(m => m.Mod.Origin != ModOrigin.Fractured && m.Match != null && kept.Contains(m.Match.LadderKey));
        if (!anyTarget && price("Orb of Annulment") is { } annul && annul * missing * all / removable.Count < each * tries)
        {
            var plainTries = (double)missing * all / removable.Count;
            var plain = new StepResult("Orb of Annulment", ["Orb of Annulment"], 1, 0, StepGoal.Target, null, [], true,
                Spec: new StepSpec(StepAction.Annul));
            return new PlanChoice(plain, StagePolicy.ClearSlot, [("Orb of Annulment", plainTries)], annul * plainTries, need, 0, kind);
        }
        List<(string, double)> expected = [("Orb of Annulment", tries), (Omen(kind), tries), .. backExpected.Select(x => (x.Currency, x.Count * risk * tries))];
        var step = new StepResult($"Orb of Annulment + {(kind == AffixKind.Prefix ? "Sinistral" : "Dextral")} Annulment",
            ["Orb of Annulment", Omen(kind)], 1, 0, StepGoal.Target, null, [], true, Spec: new StepSpec(StepAction.Annul,
                Remove: kind == AffixKind.Prefix ? RemoveRule.Prefix : RemoveRule.Suffix));
        return new PlanChoice(step, StagePolicy.ClearSlot, expected.GroupBy(x => x.Item1).Select(g => (g.Key, g.Sum(x => x.Item2))).ToList(),
            (each + risk * back) * tries, need, risk, kind);
    }
}
