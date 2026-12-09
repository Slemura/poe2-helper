namespace PoeHelper.Domain.Crafting;

public sealed partial class StageRunner
{
    // A target the attempt cannot roll (an essence, a lord mod) that an annulment stripped is brought back at once, as priced.
    private Flow AnnulLoop()
    {
        var had = NextStep.ReachedLadders(A(_item), _target);
        var flow = AnnulLoopStep();
        if (flow != Flow.Next)
            return flow;
        var normal = _start.Pool.Normal.Select(m => m.LadderKey).ToHashSet();
        var lost = had.Except(NextStep.ReachedLadders(A(_item), _target)).Where(l => !normal.Contains(l)).ToHashSet();
        if (lost.Count == 0)
            return flow;
        if (_depth > 0 || !Recover(lost))
            return Flow.Failed;
        _reached = R(_item);
        return R(_item) > _startReached ? Flow.Done : Flow.Next;
    }

    // ClearSlot: annul a mod of FillKind (any mod, when no target can be stripped) until that kind has FillTo free slots;
    // a stripped target comes back first.
    private Flow ClearSlot()
    {
        var kind = _choice.FillKind!.Value;
        var a = A(_item);
        if (Crafting.ClearSlot.Free(a, kind) >= Math.Max(1, _choice.FillTo))
            return Flow.Done;
        var (before, had) = (_item, NextStep.ReachedLadders(a, _target));
        if (_choice.Step.Spec?.Remove == RemoveRule.Any)
        {
            Spend("Orb of Annulment");
            _item = Annul(_item);
        }
        else
            _item = AnnulKind(_item, kind);
        var lost = had.Except(NextStep.ReachedLadders(A(_item), _target)).ToHashSet();
        return ReferenceEquals(before, _item) || (lost.Count > 0 && !Recover(lost)) ? Flow.Failed : Flow.Next;
    }

    // RiskyRepeat, RiskyOnce: Exalted (of FillKind) up to FillTo mods at the start; RiskyRepeat also after every recovery.
    private bool Fill()
    {
        while (_item.Mods.Count < _choice.FillTo)
        {
            Spend(RiskyEssence.FillCurrencies(_choice.FillKind));
            var added = Apply(_item, new StepSpec(StepAction.Add, Only: _choice.FillKind));
            if (added.Mods.Count == _item.Mods.Count)
                break;
            _item = added;
            if (R(_item) > _startReached)
                return true;
        }
        return false;
    }
}
