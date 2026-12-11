using System.Windows.Media;
using static PoeHelper.App.Formatting.CraftText;

namespace PoeHelper.App.ViewModels.Craft;

public static class StepRowFactory
{
    private static readonly Brush BestTierBrush = FrozenBrush.Of(Color.FromRgb(0x66, 0xBB, 0x6A));
    private static readonly Brush LowTierBrush = FrozenBrush.Of(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF));

    public static CraftStepRow Row(StepResult r, double? cost, double? perHit, string? perHitNote, MissLoop? loop, bool hasTargets,
        Func<double, IReadOnlyList<TextPart>> money, IReadOnlyList<ImageSource> icons)
    {
        if (r.Unavailable != null)
            return new CraftStepRow(r.Label.Text(), r.Unavailable.Text(), [], "", "", LowTierBrush, "", 0.45, icons, r);
        List<TextPart> costText;
        if (r.Plan != null)
            costText = cost == null ? [Strings.Steps_NoPrice] : ["≈ ", .. money(cost.Value), Strings.Steps_ToHitOnAverage];
        else
        {
            costText = cost == null ? [Strings.Steps_NoPrice] : [Strings.Steps_Attempt, .. money(cost.Value)];
            if (perHit != null && hasTargets && (r.GoodLabel == StepGoal.Target || r.Spec?.Action == StepAction.Divine))
                costText = [.. costText, " · ≈ ", .. money(perHit.Value), Strings.Steps_PerHit];
            if (perHitNote != null && hasTargets)
                costText = [.. costText, (perHit != null ? " " : " · ") + perHitNote];
        }
        var detail = r.Outcomes.Count > 0
            ? Strings.Steps_MostLikely + string.Join("; ", r.Outcomes.Take(3).Select(o => $"{o.Text} {Percent(o.Chance)}"))
            : "";
        if (r.Spec?.Essence is { } essence && r.Outcomes.Count > 0)
            detail = UiText.Format(Strings.Steps_Guaranteed, r.Outcomes[0].Text) +
                     (essence.PerfectEssence ? Strings.Steps_PerfectEssence : Strings.Steps_MagicBecomesRare);
        if (r.Spec is { Action: StepAction.Add, Count: 4 })
            detail = Strings.Steps_Alchemy;
        if (r.Spec?.Echo == true)
            detail += Strings.Steps_Echo;
        if (r.Plan != null)
            detail = Strings.Steps_OnAverage + string.Join(", ", r.Plan.Select(x => $"{(x.Count == Math.Round(x.Count) ? "" : "≈ ")}{Math.Ceiling(x.Count - 1e-9):0}× {GameNames.Of(x.Currency)}")) +
                     Strings.Steps_NextStep + (detail.Length > 0 ? " · " + detail : "");
        if (r.Approximate)
            detail += (detail.Length > 0 ? " · " : "") + (r.Spec?.Lord != null
                ? UiText.Format(Strings.Steps_LordApprox, r.Spec.Lord)
                : Strings.Steps_RevealApprox);
        // A miss takes a slot: how to clear it (the cheapest way) and what it all costs on average.
        if ((loop ?? (r.Loops is { Count: > 0 } loops ? loops[0] : null)) is { } l && hasTargets && r.Good > 0)
            detail += (detail.Length > 0 ? " · " : "") + UiText.Format(Strings.Steps_MissTakesSlot, GameNames.Of(l.How)) +
                      (l.Risk > 0 ? UiText.Format(Strings.Steps_MissRisk, Percent(l.Risk)) : "") +
                      Strings.Steps_MissTotal + string.Join(", ", l.Expected.Select(x => $"{Math.Ceiling(x.Count - 1e-9):0}× {GameNames.Of(x.Currency)}"));
        var showGood = hasTargets || r.GoodLabel == StepGoal.RemoveExtra || r.Plan != null;
        return new CraftStepRow(r.Label.Text(), detail, costText,
            showGood ? Percent(r.Good) : "", showGood ? r.GoodLabel.Text() : "",
            r.Good > 0 ? BestTierBrush : LowTierBrush,
            r.Risk > 0 ? UiText.Format(Strings.Steps_Risk, Percent(r.Risk)) : "", 1, icons, r, hasTargets);
    }
}
