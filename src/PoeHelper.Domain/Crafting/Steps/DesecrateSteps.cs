namespace PoeHelper.Domain.Crafting;

// An item holds one desecrated mod at most. Lord mods exist only on desecration: a plain bone cannot give them
// but would take the only desecration slot, so it gets 0 and a warning; lord omens reveal only that lord's mods.
internal sealed class DesecrateSteps
{
    private readonly StepContext _ctx;
    private readonly MissLoops _loops;
    private readonly BoneOutcomes _bones;
    private readonly bool _hasDesecrated;
    private readonly List<AffixMod> _lordTargets;
    private readonly Phrase? _lordWarning;

    public DesecrateSteps(StepContext ctx, MissLoops loops)
    {
        _ctx = ctx;
        _loops = loops;
        _bones = new BoneOutcomes(ctx);
        _hasDesecrated = ctx.Mods.Any(m => m.Desecrated);
        var normalLadders = ctx.Pool.Normal.Select(m => m.LadderKey).ToHashSet();
        var onItem = ctx.Mods.Where(m => m.Ladder != null).Select(m => m.Ladder!).ToHashSet();
        _lordTargets = ctx.Pool.Desecrated
            .Where(m => ctx.Target.Ladders.Contains(m.LadderKey) && !normalLadders.Contains(m.LadderKey) && !onItem.Contains(m.LadderKey))
            .GroupBy(m => m.LadderKey).Select(g => g.OrderBy(m => m.Tier).First()).ToList();
        _lordWarning = _lordTargets.Count == 0 ? null
            : Phrase.Of(PhraseKey.TakesLordSlot, _lordTargets[0].Text);
    }

    public IEnumerable<StepResult> Evaluate()
    {
        if (CraftCurrencies.Bone(_ctx.Item.ItemClass) is not { } bone)
            yield break;
        foreach (var (prefix, min) in new[] { ("Gnawed", 0), ("Preserved", 0), ("Ancient", 40) })
        {
            var name = $"{prefix} {bone}";
            var tooHigh = prefix == "Gnawed" && _ctx.Ilvl > 64 ? Phrase.Of(PhraseKey.OnlyLowItemLevel) : null;
            yield return Desecrate(name, [name], min, null, tooHigh);
            yield return Desecrate($"{name} + Sinistral Necromancy", [name, "Omen of Sinistral Necromancy"], min, AffixKind.Prefix, tooHigh);
            yield return Desecrate($"{name} + Dextral Necromancy", [name, "Omen of Dextral Necromancy"], min, AffixKind.Suffix, tooHigh);
            // Abyssal Echoes stacks with the other bone omens: the reveal options can be rerolled once.
            const string echoes = "Omen of Abyssal Echoes";
            yield return Desecrate($"{name} + Abyssal Echoes", [name, echoes], min, null, tooHigh, echo: true);
            yield return Desecrate($"{name} + Sinistral Necromancy + Abyssal Echoes", [name, "Omen of Sinistral Necromancy", echoes], min,
                AffixKind.Prefix, tooHigh, echo: true);
            yield return Desecrate($"{name} + Dextral Necromancy + Abyssal Echoes", [name, "Omen of Dextral Necromancy", echoes], min,
                AffixKind.Suffix, tooHigh, echo: true);
            if (bone == "Rib")
                continue;
            foreach (var lord in _lordTargets.Select(AffixSources.Lord).OfType<string>().Distinct())
                if (CraftCurrencies.LordOmen(lord) is { } omen)
                {
                    yield return Lord($"{name} + {omen}", [name, omen], min, lord, tooHigh);
                    yield return Lord($"{name} + {omen} + Abyssal Echoes", [name, omen, echoes], min, lord, tooHigh, echo: true);
                }
        }
    }

    private StepResult Desecrate(Phrase label, string[] currencies, int min, AffixKind? only, Phrase? unavailable, bool echo = false)
    {
        var state = _ctx.State;
        unavailable ??= _hasDesecrated ? Phrase.Of(PhraseKey.SecondDesecration) : null;
        if (unavailable != null)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, unavailable, [], false, true);
        if (_ctx.FreeKinds == 0)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, AddSteps.NoSlots, [], false, true);
        if (_ctx.AddOne(state, min, only, _ctx.DesecrateHit) is not { } add)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target,
                Phrase.Of(only != null && !state.Free(only.Value) ? PhraseKey.NoFreeSlotOfKind : PhraseKey.NoSuitableMods), [], false, true);
        var good = _lordWarning != null ? 0 : _bones.Hit(state, min, only, echo);
        var warning = _lordWarning ?? (add.Dist.Any(d => _ctx.Hit(d.Mod) && !_ctx.DesecrateHit(d.Mod))
            ? Phrase.Of(PhraseKey.NormalOnlyTargetWarning) : null);
        // What the reveal ends with (3 options, a target taken when offered; Abyssal Echoes rerolls them once),
        // not what a plain mod roll would give.
        var revealed = _bones.Mods(state, min, only, echo)?.SelectMany(o => o.Item2.Select(m => (m, o.Item1))).ToList();
        return new StepResult(label, currencies, good, 0, StepGoal.Target, null, _ctx.Top(revealed ?? add.Dist), false, true,
            new StepSpec(StepAction.Desecrate, min, only, Echo: echo), warning,
            Loops: good <= 0 ? [] : StepContext.Loops(PlainAnnulLoop(currencies, min, only, echo), MissLoops.Light(currencies, good)));
    }

    // Plain annulment could strip a target already on the item, after which no second bone applies.
    private MissLoop? PlainAnnulLoop(string[] currencies, int min, AffixKind? only, bool echo) =>
        _ctx.Mods.Any(m => !m.Fractured && _ctx.IsTarget(m))
            ? null
            : _loops.Annul(currencies, s => _bones.Mods(s, min, only, echo), _loops.AnnulRisk(1), desecrated: true);

    private StepResult Lord(Phrase label, string[] currencies, int min, string lord, Phrase? unavailable, bool echo = false)
    {
        var state = _ctx.State;
        unavailable ??= _hasDesecrated ? Phrase.Of(PhraseKey.SecondDesecration)
            : _ctx.FreeKinds == 0 ? AddSteps.NoSlots : null;
        if (unavailable != null)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, unavailable, [], false, true);
        var ladders = ModCandidates.Lord(_ctx.Pool, _ctx.Ilvl, state.Families, state.Free, min, lord)
            .GroupBy(m => m.LadderKey).Select(g => g.OrderBy(m => m.Tier).First()).ToList();
        if (ladders.Count == 0)
            return new StepResult(label, currencies, 0, 0, StepGoal.Target, Phrase.Of(PhraseKey.NoLordMods, lord), [], false, true);
        var hits = ladders.Count(_ctx.Hit);
        // Lord weights are unknown: 3 distinct of N equally likely ladders, P(hit) = 1 - C(N-h, 3) / C(N, 3).
        double miss = 1;
        for (var i = 0; i < Math.Min(3, ladders.Count); i++)
            miss *= (double)(ladders.Count - hits - i) / (ladders.Count - i);
        // Abyssal Echoes: a second independent set of options when the first misses.
        miss = Math.Max(0, miss);
        var good = hits == 0 ? 0 : 1 - (echo ? miss * miss : miss);
        var each = 1.0 / ladders.Count;
        var outcomes = ladders.OrderByDescending(_ctx.Hit).Take(4).Select(m => (m.Text, Math.Min(1, 3 * each))).ToList();
        return new StepResult(label, currencies, good, 0, StepGoal.Target, null, outcomes, false, true,
            Loops: StepContext.Loops(MissLoops.Light(currencies, good)), Spec: new StepSpec(StepAction.Desecrate, min, Lord: lord, Echo: echo));
    }
}
