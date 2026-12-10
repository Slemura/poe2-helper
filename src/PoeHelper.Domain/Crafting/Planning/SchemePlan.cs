namespace PoeHelper.Domain.Crafting;

// The player's slot-careful scheme, priced by the same sandbox runs as the searched plan, to compare the two and follow it:
// the fracture target from a white base (Greater Transmutation, Regal, Exalted to 4 mods + Fracturing, junk annulled while
// nothing else can be stripped); then the plain targets (Chaos while no collected target can be lost, after that Greater
// Exalted + the Exaltation omen of the target's kind, a miss annulled with the Annulment omen of that kind); then essence
// targets (Exalted + Exaltation omen junk of the other kind up to full slots, then Perfect Essence + Crystallisation of it);
// desecrated targets last (Preserved Collarbone + Blackblooded, a miss annulled with Omen of Light). Where the scheme's
// action does not apply to the item, the nearest one of its kind, else the cheapest.
// The order of the plain targets is the player's call in the scheme: every order is walked and the cheapest one is priced.
public static class SchemePlan
{
    private const int MaxOrders = 6;

    // Null when the scheme does not apply: no fracture target, not a white base, or no prices for its currencies.
    public static GoalPlanResult? Build(CraftAnalysis white, CraftTarget target, int goal, Func<string, double?> price, int seed = 7,
        CancellationToken ct = default)
    {
        if (white.Item.Rarity != "Normal" || target.Fracture is not { } fix || price(FracturePlan.Fracturing) == null)
            return null;
        var groups = PlanTargets.Groups(white, target);
        if (groups.FirstOrDefault(g => g.Ladders.Contains(fix)) is not { } first)
            return null;
        var start = new Walk(white, target, price, new Random(seed), ct);
        if (!start.Fracture(first, goal))
            return null;
        var rest = groups.Where(g => g != first).ToList();
        start.ClearJunk(rest);
        var best = Best(start, white.Pool, rest, goal, seed, ct);
        var path = new GoalPlanResult(0, goal, best.Stages, best.Total, null);
        return new PlanAverager(white, target, path, price, seed, goal, restart: true, ct).Average();
    }

    // The scheme from a bought rare: its targets stay, the others are added as above (no Fracturing, no new bases;
    // a target stripped by a risky Annulment is collected again).
    public static GoalPlanResult? Finish(CraftAnalysis rare, CraftTarget target, int goal, Func<string, double?> price, int seed = 7,
        CancellationToken ct = default)
    {
        if (rare.Item.Rarity != "Rare")
            return null;
        var start = new Walk(rare, target, price, new Random(seed), ct);
        var best = Best(start, rare.Pool, PlanTargets.Groups(rare, target), goal, seed, ct);
        if (best.Reached < goal || best.Stages.Count == 0)
            return null;
        var path = new GoalPlanResult(NextStep.Reached(rare, target), goal, best.Stages, best.Total, null);
        return new PlanAverager(rare, target, path, price, seed, goal, restart: false, ct).Average();
    }

    // Plain targets in every order (the cheapest walk wins), then essence and desecrated ones.
    private static Walk Best(Walk start, ModPool pool, List<TargetGroup> rest, int goal, int seed, CancellationToken ct)
    {
        var plain = rest.Where(g => Source(pool, g) == AffixSource.Normal).ToList();
        var tail = rest.Where(g => Source(pool, g) == AffixSource.Essence)
            .Concat(rest.Where(g => Source(pool, g) == AffixSource.Desecrated)).ToList();
        Walk? best = null;
        foreach (var order in Orders(plain).Take(MaxOrders))
        {
            ct.ThrowIfCancellationRequested();
            var walk = start.Copy(seed + 1);
            foreach (var g in order.Concat(tail))
                if (walk.Reached >= goal || !walk.Target(g))
                    break;
            if (best == null || walk.Reached > best.Reached || (walk.Reached == best.Reached && walk.Total < best.Total))
                best = walk;
        }
        return best!;
    }

    private static IEnumerable<List<TargetGroup>> Orders(List<TargetGroup> groups)
    {
        if (groups.Count <= 1)
        {
            yield return groups;
            yield break;
        }
        foreach (var g in groups)
            foreach (var rest in Orders(groups.Where(x => x != g).ToList()))
                yield return [g, .. rest];
    }

    private static string Literal(PlanChoice c) => c.Step.Label.Literal ?? "";

    private static Func<IEnumerable<PlanChoice>, PlanChoice?> Named(string label, StagePolicy policy) =>
        all => all.FirstOrDefault(c => c.Policy == policy && Literal(c) == label);

    private static Func<IEnumerable<PlanChoice>, PlanChoice?> Cheapest(Func<PlanChoice, bool> rule) =>
        all => all.Where(rule).MinBy(c => c.Cost!.Value);

    // Plain mods first, then essence, then desecrated (lord) ones.
    private static AffixSource Source(ModPool pool, TargetGroup g) =>
        pool.Normal.Any(m => g.Ladders.Contains(m.LadderKey)) ? AffixSource.Normal
        : pool.Essence.Any(m => g.Ladders.Contains(m.LadderKey)) ? AffixSource.Essence
        : AffixSource.Desecrated;

    // One walk of the scheme: the item after each stage is one sandbox run, as in the search.
    private sealed class Walk(CraftAnalysis white, CraftTarget target, Func<string, double?> price, Random rng, CancellationToken ct)
    {
        private CraftAnalysis? _at;

        private CraftAnalysis _item { get => _at ?? white; set => _at = value; }

        public List<PlanStage> Stages { get; private init; } = [];
        public double Total { get; private set; }
        public int Reached => NextStep.Reached(_item, target);

        public Walk Copy(int seed) => new(white, target, price, new Random(seed), ct) { _at = _item, Stages = [.. Stages], Total = Total };

        public bool Fracture(TargetGroup first, int goal)
        {
            if (Pick(first, Named("Greater Orb of Transmutation", StagePolicy.Fresh),
                    Cheapest(c => c.Policy == StagePolicy.Fresh && Literal(c).Contains("Transmutation", StringComparison.Ordinal)),
                    Cheapest(c => c.Policy == StagePolicy.Fresh)) is not var (choice, stageTarget) || !Run(choice, stageTarget, first))
                return false;
            if (_item.Item.Rarity == "Magic" && price("Regal Orb") is { } regal &&
                !Run(new PlanChoice(new StepResult("Regal Orb", ["Regal Orb"], 1, 0, StepGoal.MakeRare, null, [], false,
                        Spec: new StepSpec(StepAction.Add, Rarity: "Rare")), StagePolicy.Once, [("Regal Orb", 1)], regal),
                    Kept(), new TargetGroup([], Phrase.Of(PhraseKey.MakeRareGoal))))
                return false;
            if (FracturePlan.Choice(_item, target, goal, price, Total, restart: true) is not { } fc ||
                FracturePlan.Run(_item, target, 200, rng, ct) is not { Hit: true } fr)
                return false;
            Stages.Add(new PlanStage(fc, 1, fr.Item, FracturePlan.Goal(fc, true), new HashSet<string>(), fc.Cost!.Value, fc.Expected));
            Total += fc.Cost!.Value;
            _item = CraftAnalysis.Create(fr.Item, white.Pool);
            return true;
        }

        // Junk annulled while only the fractured target is on the item: slots for the targets of each kind.
        public void ClearJunk(List<TargetGroup> rest)
        {
            foreach (var kind in new[] { AffixKind.Prefix, AffixKind.Suffix })
                if (ClearSlot.Need(_item, target, rest, kind) is > 0 and var need &&
                    ClearSlot.Choice(_item, Kept(), kind, price, need) is { Risk: <= 1e-9 } clear)
                    Run(clear, Kept(), new TargetGroup([], ClearSlot.Goal(kind)));
        }

        public bool Target(TargetGroup g)
        {
            var own = ClearSlot.KindOf(_item, g);
            // Nothing but the fractured target collected: Chaos and a plain Annulment cannot strip anything yet.
            var safe = !_item.Mods.Any(m => m.Mod.Origin != ModOrigin.Fractured && m.Match != null &&
                                            NextStep.ReachedLadders(_item, target).Contains(m.Match.LadderKey));
            var omen = own == AffixKind.Suffix ? "Dextral" : "Sinistral";
            Func<IEnumerable<PlanChoice>, PlanChoice?>[] rules = Source(white.Pool, g) switch
            {
                // Junk of the other kind up to full slots first (the most fill), then Perfect Essence + Crystallisation of it.
                AffixSource.Essence =>
                [
                    all => all.Where(c => c.Policy == StagePolicy.RiskyOnce && c.FillKind != null && c.FillKind != own)
                        .OrderByDescending(c => c.FillTo).ThenBy(c => c.Cost!.Value).FirstOrDefault(),
                ],
                AffixSource.Desecrated =>
                [
                    Named("Preserved Collarbone + Omen of the Blackblooded", StagePolicy.LightLoop),
                    Cheapest(c => c.Policy == StagePolicy.LightLoop),
                ],
                // Chaos while nothing but the fractured target can be lost; then Greater Exalted + the Exaltation omen of
                // the target's kind, a miss annulled with the Annulment omen of that kind.
                _ => safe
                    ? [Named("Chaos Orb", StagePolicy.Repeat), Cheapest(c => c.Policy == StagePolicy.Repeat && c.Step.Spec?.Action == StepAction.Chaos)]
                    : [Named($"Greater Exalted Orb + {omen} Exaltation", StagePolicy.AnnulKindLoop),
                        Cheapest(c => c.Policy == StagePolicy.AnnulKindLoop && c.Step.Spec?.Only == own)],
            };
            if (Pick(g, rules) is not var (choice, stageTarget))
            {
                // The kind is full of junk: free a slot first, as the search does.
                if (own is not { } kind || ClearSlot.Choice(_item, Kept(), kind, price) is not { } clear ||
                    !Run(clear, Kept(), new TargetGroup([], ClearSlot.Goal(kind))) || Pick(g, rules) is not var (again, againTarget))
                    return false;
                (choice, stageTarget) = (again, againTarget);
            }
            return Run(choice, stageTarget, g);
        }

        private bool Run(PlanChoice choice, CraftTarget stageTarget, TargetGroup g)
        {
            if (StageRunner.Run(_item, choice, stageTarget, rng, price, ct: ct) is not { } run)
                return false;
            _item = CraftAnalysis.Create(run.Item, white.Pool);
            Stages.Add(new PlanStage(choice, NextStep.Reached(_item, target), run.Item, g.Text, g.Ladders, choice.Cost!.Value, choice.Expected));
            Total += choice.Cost!.Value;
            return true;
        }

        private CraftTarget Kept() => target with { Ladders = NextStep.ReachedLadders(_item, target).ToHashSet(), Whole = target.Ladders };

        // The first of the scheme's actions that applies to this item; the cheapest of all when none does.
        private (PlanChoice Choice, CraftTarget Target)? Pick(TargetGroup g, params Func<IEnumerable<PlanChoice>, PlanChoice?>[] rules)
        {
            var stageTarget = target with { Ladders = NextStep.ReachedLadders(_item, target).Concat(g.Ladders).ToHashSet(), Whole = target.Ladders };
            var all = PlanChoices.All(_item, stageTarget, price, _item.Item.Rarity == "Normal", PlanChoices.Recovery(_item, target, price), target)
                .Where(c => c.Cost != null).ToList();
            var choice = rules.Select(r => r(all)).FirstOrDefault(c => c != null) ?? all.MinBy(c => c.Cost!.Value);
            return choice != null ? (choice, stageTarget) : null;
        }
    }
}
