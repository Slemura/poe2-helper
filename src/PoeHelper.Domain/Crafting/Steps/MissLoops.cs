namespace PoeHelper.Domain.Crafting;

internal sealed class MissLoops(StepContext ctx)
{
    public const string KindLoop = "Orb of Annulment + Sinistral/Dextral Annulment";

    public double AnnulRisk(int added) =>
        ctx.Mods.Count(m => !m.Fractured && ctx.IsTarget(m)) / (double)(ctx.Mods.Count(m => !m.Fractured) + added);

    public MissLoop? Annul(string[] attempt, AttemptOutcomes outcomes, double risk, bool desecrated = false,
        bool byKind = false, AffixKind? only = null)
    {
        if (new AnnulChain(ctx, outcomes, desecrated, byKind, only).Solve() is not { } solved)
            return null;
        var (triesOut, annulsOut, suffixOut, strips) = solved;
        if (!byKind)
            return new MissLoop("Orb of Annulment", [.. attempt.Select(c => (c, triesOut[0])), ("Orb of Annulment", annulsOut[0])], risk, strips);
        double prefixAnnuls = Math.Max(0, annulsOut[0]), suffixAnnuls = Math.Max(0, suffixOut![0]);
        List<(string, double)> spent = [.. attempt.Select(c => (c, triesOut[0])), ("Orb of Annulment", prefixAnnuls + suffixAnnuls)];
        if (prefixAnnuls > 1e-9)
            spent.Add(("Omen of Sinistral Annulment", prefixAnnuls));
        if (suffixAnnuls > 1e-9)
            spent.Add(("Omen of Dextral Annulment", suffixAnnuls));
        return new MissLoop(KindLoop, spent, risk, strips);
    }

    // Annulment by kind only pays off when targets are on the item; the first clean-up risks the target share of that kind.
    public MissLoop? ByKind(string[] attempt, AttemptOutcomes outcomes, AffixKind? only)
    {
        if (!ctx.Mods.Any(m => !m.Fractured && ctx.IsTarget(m)))
            return null;
        double Share(AffixKind kind)
        {
            var ofKind = ctx.Mods.Where(m => !m.Fractured && m.Kind == kind).ToList();
            return ofKind.Count(ctx.IsTarget) / (double)(ofKind.Count + 1);
        }
        var risk = only is { } k ? Share(k) : Math.Min(Share(AffixKind.Prefix), Share(AffixKind.Suffix));
        return Annul(attempt, outcomes, risk, byKind: true, only: only);
    }

    // Omen of Light removes only the desecrated miss: 1/p bones and (1 - p)/p clean-ups on average.
    public static MissLoop? Light(string[] attempt, double hit) => hit <= 0 ? null : new MissLoop("Orb of Annulment + Omen of Light",
        [.. attempt.Select(c => (c, 1 / hit)), ("Orb of Annulment", (1 - hit) / hit), ("Omen of Light", (1 - hit) / hit)], 0);
}
