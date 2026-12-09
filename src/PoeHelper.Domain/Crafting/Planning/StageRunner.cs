namespace PoeHelper.Domain.Crafting;

// One sandbox run of a stage: the action is repeated (cleaning up misses like the model does) until the item has
// more targets than at the start. Null when it does not get there within MaxSteps actions.
public sealed partial class StageRunner
{
    private const int MaxSteps = 50_000;
    // A stage that strips collected targets again and again (Chaos with half of the mods being targets) does not get
    // there; every recovery is a search of its own, so past this many the run counts as failed: at least MaxRecoveries,
    // or several times the recoveries the model expects (Risk x tries), so a cheap recovery planned often still fits.
    private const int MaxRecoveries = 25;
    private const int RecoverySpread = 4;
    private readonly int _maxRecoveries;

    private readonly CraftAnalysis _start;
    private readonly PlanChoice _choice;
    private readonly StepSpec _spec;
    private readonly CraftTarget _target;
    private readonly Random _rng;
    private readonly CancellationToken _ct;
    private readonly Func<string, double?>? _price;
    private readonly int _depth;
    private readonly bool _bone;
    private readonly Dictionary<string, double> _used = new();
    private CraftItem _item;
    private int _startReached;
    private int _reached;
    private int _recoveries;
    private string[] _currencies;

    private StageRunner(CraftAnalysis start, PlanChoice choice, CraftTarget target, Random rng,
        Func<string, double?>? price, int depth, CancellationToken ct)
    {
        _start = start;
        _choice = choice;
        _spec = choice.Step.Spec!;
        _target = target;
        _rng = rng;
        _ct = ct;
        _price = price;
        _depth = depth;
        _bone = _spec.Action == StepAction.Desecrate;
        _item = start.Item;
        _currencies = choice.Step.Currencies.ToArray();
        var tries = choice.Expected.Where(x => choice.Step.Currencies.Contains(x.Currency)).Select(x => x.Count).DefaultIfEmpty(0).Max();
        _maxRecoveries = Math.Max(MaxRecoveries, (int)Math.Ceiling(RecoverySpread * choice.Risk * tries));
    }

    private enum Flow { Check, Next, Done, Failed }

    private StageRun Result => new(_item, _used);

    // price: for RiskyRepeat, how to bring back a stripped target; null waits until it rolls again.
    public static StageRun? Run(CraftAnalysis start, PlanChoice choice, CraftTarget target, Random rng,
        Func<string, double?>? price = null, int depth = 0, CancellationToken ct = default) =>
        new StageRunner(start, choice, target, rng, price, depth, ct).Execute();

    private StageRun? Execute()
    {
        if (_choice.Policy == StagePolicy.Divine)
            return DivineRun.Run(_start, _target, _rng, MaxSteps);
        if (_choice.Policy == StagePolicy.Fracture)
            return FracturePlan.Run(_start, _target, 1, _rng, _ct) is { } f ? new StageRun(f.Item, f.Used) : null;

        _startReached = R(_item);
        _reached = _startReached;
        if (_choice.Policy == StagePolicy.RiskyRepeat)
        {
            if (Fill())
                return Result;
            _currencies = [_choice.Expected.First(x => x.Currency.Contains("Chaos", StringComparison.Ordinal)).Currency];
        }
        if (_choice.Policy == StagePolicy.RiskyOnce && Fill())
            return Result;
        for (var n = 0; n < MaxSteps; n++)
        {
            if ((n & 255) == 0)
                _ct.ThrowIfCancellationRequested();
            switch (Step())
            {
                case Flow.Done:
                    return Result;
                case Flow.Failed:
                    return null;
                case Flow.Next:
                    continue;
            }
            if (R(_item) > _startReached)
                return Result;
        }
        return null;
    }

    private Flow Step() => _choice.Policy switch
    {
        StagePolicy.Once => Once(),
        StagePolicy.Fresh => Fresh(),
        StagePolicy.Repeat => Repeat(),
        StagePolicy.RiskyRepeat => RiskyRepeat(),
        StagePolicy.RiskyOnce => RiskyOnce(),
        StagePolicy.ClearSlot => ClearSlot(),
        StagePolicy.LightLoop => LightLoop(),
        StagePolicy.AnnulLoop or StagePolicy.AnnulKindLoop => AnnulLoop(),
        StagePolicy.Strategy => Strategy(),
        _ => Flow.Check,
    };

    private Flow Once()
    {
        Spend(_currencies);
        _item = Attempt(_item);
        return Flow.Done;
    }

    // A miss means a new base: the same item as at the stage start.
    private Flow Fresh()
    {
        Spend(_currencies);
        var fresh = Attempt(_start.Item);
        if (R(fresh) > _startReached)
        {
            _item = fresh;
            return Flow.Done;
        }
        return ReferenceEquals(fresh, _start.Item) ? Flow.Failed : Flow.Next;
    }

    private Flow Repeat()
    {
        Spend(_currencies);
        _item = Attempt(_item);
        return Flow.Check;
    }

    // Chaos stripped a collected target: bring it back with the cheapest safe action. Swapping one target for another is no loss.
    private Flow RiskyRepeat()
    {
        Spend(_currencies);
        var had = NextStep.ReachedLadders(A(_item), _target);
        _item = Attempt(_item);
        var lost = had.Except(NextStep.ReachedLadders(A(_item), _target)).ToHashSet();
        if (lost.Count == 0 || R(_item) >= _startReached || _price == null || _depth >= 2)
            return Flow.Check;
        if (!Recover(lost))
            return Flow.Failed;
        return Fill() ? Flow.Done : Flow.Check;
    }

    // One action that may strip a collected target (Perfect Essence, an Annulment that frees a slot): bring the target back;
    // the essence mod or the free slot stays, so that ends the stage.
    private Flow RiskyOnce()
    {
        Spend(_currencies);
        var (before, had) = (_item, NextStep.ReachedLadders(A(_item), _target));
        _item = Attempt(_item);
        var lost = had.Except(NextStep.ReachedLadders(A(_item), _target)).ToHashSet();
        return ReferenceEquals(before, _item) ? Flow.Failed : lost.Count == 0 || Recover(lost) ? Flow.Done : Flow.Failed;
    }

    // The cheapest safe action for the stripped targets, run as a nested stage; false when there is none. Bringing a target
    // back with a risky action does not pay: its failed runs cost more than the safe way (GoalPlanGoldenTests "rare").
    private bool Recover(IReadOnlySet<string> lost)
    {
        if (_price == null || _depth >= 2 || ++_recoveries > _maxRecoveries ||
            PlanChoices.ForStage(A(_item), _target, lost, _price, out var backTarget, risky: false, depth: _depth + 1) is not { } back ||
            Run(A(_item), back, backTarget, _rng, _price, _depth + 1, _ct) is not { } returned)
            return false;
        foreach (var (currency, count) in returned.Used)
            _used[currency] = _used.GetValueOrDefault(currency) + count;
        _item = returned.Item;
        return true;
    }

    private Flow LightLoop()
    {
        if (_item.Mods.Any(m => m.Origin == ModOrigin.Desecrated) && R(_item) <= _startReached)
        {
            Spend("Orb of Annulment", "Omen of Light");
            _item = Annul(_item, RemoveRule.Desecrated);
            return Flow.Next;
        }
        Spend(_currencies);
        _item = Attempt(_item);
        return Flow.Check;
    }

    private Flow AnnulLoopStep()
    {
        if (_bone && _item.Mods.Any(m => m.Origin == ModOrigin.Desecrated))
        {
            Spend("Orb of Annulment");
            _item = Annul(_item);
            _reached = R(_item);
            return Flow.Next;
        }
        var added = Attempt(_item);
        var junk = added.Mods.Count - _item.Mods.Count;
        if (junk <= 0)
        {
            if (_choice.Policy == StagePolicy.AnnulKindLoop)
                _item = AnnulKind(_item, _spec.Only ?? StageRules.ForcedKind(A(_item), _target));
            else
            {
                Spend("Orb of Annulment");
                _item = Annul(_item);
            }
            _reached = R(_item);
            return Flow.Next;
        }
        Spend(_currencies);
        var before = _item.Mods.Count;
        _item = added;
        var now = R(_item);
        if (now > _startReached)
            return Flow.Done;
        if (_choice.Policy == StagePolicy.AnnulKindLoop)
        {
            var after = A(_item);
            var kept = NextStep.ReachedLadders(after, _target);
            foreach (var kind in after.Mods.Skip(before).Where(m => m.Match == null || !kept.Contains(m.Match.LadderKey))
                         .Select(m => m.Mod.Kind).ToList())
                _item = AnnulKind(_item, kind);
            _reached = R(_item);
            return Flow.Next;
        }
        // Targets that rolled (a stripped one came back) stay, junk goes.
        for (var j = 0; !_bone && j < junk - (now - _reached); j++)
        {
            Spend("Orb of Annulment");
            _item = Annul(_item);
        }
        _reached = R(_item);
        return Flow.Next;
    }

    private Flow Strategy()
    {
        var chaos = _choice.Expected[^1].Currency;
        var removable = _item.Mods.Count(m => m.Origin != ModOrigin.Fractured);
        if (_item.Rarity == "Normal")
        {
            Spend("Orb of Transmutation");
            _item = Apply(_item, new StepSpec(StepAction.Add, Rarity: "Magic"));
        }
        else if (_item.Rarity == "Magic")
        {
            Spend("Regal Orb");
            _item = Apply(_item, new StepSpec(StepAction.Add, Rarity: "Rare"));
        }
        else if (removable >= 2)
        {
            Spend("Orb of Annulment");
            _item = Annul(_item);
        }
        else
        {
            Spend(chaos);
            _item = Apply(_item, new StepSpec(StepAction.Chaos, StageRules.MinLevel(chaos)));
        }
        return Flow.Check;
    }

    private CraftItem Attempt(CraftItem i)
    {
        var res = CraftSim.Apply(A(i), _spec, _rng);
        if (res is not { RevealIndex: { } index, RevealOptions: { Count: > 0 } options })
            return res.Item;
        var before = R(i);
        var after = Reveal(res.Item, index, options);
        if (R(after) <= before && res.RevealPool != null && CraftSim.RevealOptions(res.RevealPool, _rng) is { Count: > 0 } again)
            after = Reveal(res.Item, index, again);
        return after;
    }

    private CraftItem Reveal(CraftItem i, int index, IReadOnlyList<AffixMod> options) =>
        options.Select(o => CraftSim.Reveal(i, index, o, _rng)).MaxBy(R)!;

    private CraftItem AnnulKind(CraftItem i, AffixKind kind)
    {
        Spend("Orb of Annulment", kind == AffixKind.Prefix ? "Omen of Sinistral Annulment" : "Omen of Dextral Annulment");
        return Annul(i, kind == AffixKind.Prefix ? RemoveRule.Prefix : RemoveRule.Suffix);
    }

    private void Spend(params string[] names)
    {
        foreach (var n in names)
            _used[n] = _used.GetValueOrDefault(n) + 1;
    }

    private CraftAnalysis A(CraftItem i) => CraftAnalysis.Create(i, _start.Pool);
    private int R(CraftItem i) => NextStep.Reached(A(i), _target);
    private CraftItem Apply(CraftItem i, StepSpec s) => CraftSim.Apply(A(i), s, _rng).Item;
    private CraftItem Annul(CraftItem i, RemoveRule rule = RemoveRule.Any) => Apply(i, new StepSpec(StepAction.Annul, Remove: rule));

}
