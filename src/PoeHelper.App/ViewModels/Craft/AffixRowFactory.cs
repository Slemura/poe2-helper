using System.Globalization;
using System.Windows;

namespace PoeHelper.App.ViewModels.Craft;

// Catalog rows: a ladder of tiers, an essence-only mod or a mod of another poe2db section.
public static class AffixRowFactory
{
    public static CraftRow LadderRow(List<AffixMod> ladder, int ilvl, IReadOnlySet<string> blocked, IReadOnlySet<AffixKind> full,
        CraftAnalysis? analysis, Dictionary<AffixKind, double> totals, IReadOnlySet<string>? targets, IReadOnlyList<SourceOption> sources,
        IReadOnlySet<string>? normalOnly, IReadOnlyDictionary<string, int> tierPick, SourceGroup group)
    {
        var available = ladder.Where(m => m.Level <= ilvl).ToList();
        var best = available.FirstOrDefault() ?? ladder[^1];
        var top = ladder[0];
        var onItem = analysis?.Mods.FirstOrDefault(m => m.Match != null && m.Match.LadderKey == top.LadderKey);
        var noSlot = full.Contains(top.Kind);
        var isBlocked = top.SharesFamily(blocked) || noSlot;
        var weight = available.Where(m => m.Weight != null).Sum(m => m.Weight!.Value);
        double? chance = !isBlocked && available.Count > 0 && totals.TryGetValue(top.Kind, out var total) && total > 0 && weight > 0
            ? weight / total : null;

        var detail = available.Count == 0
            ? UiText.Format(Strings.Affix_NotAtIlvl, ladder[^1].Level)
            : available.Count == ladder.Count
                ? UiText.Format(Strings.Affix_Tiers, ladder.Count)
                : UiText.Format(Strings.Affix_TiersAtIlvl, ilvl, best.Tier, ladder.Count, ladder.Count, top.Level);
        if (onItem != null)
            detail += UiText.Format(Strings.Affix_OnItem, onItem.Match!.Tier);
        else if (noSlot)
            detail += top.Kind == AffixKind.Prefix ? Strings.Affix_NoFreePrefix : Strings.Affix_NoFreeSuffix;
        else if (isBlocked)
            detail += Strings.Affix_FamilyTaken;
        var range = available.Count == 0 ? UiText.Format(Strings.Affix_NoteFromIlvl, ladder[^1].Level)
            : best.Tier == ladder[^1].Tier ? $"T{best.Tier}" : $"T{best.Tier}–T{ladder[^1].Tier}";

        return new CraftRow
        {
            Kind = top.Kind,
            Ladder = top.LadderKey,
            Text = CraftLocal.Text(best),
            SourceOptions = sources,
            CategoryBrush = CraftColors.Category(ModLook.Category(top.Tags, [top.Text])),
            CategoryLabel = ModLook.Category(top.Tags, [top.Text]).Text(),
            Detail = detail,
            Note = Note(range, onItem?.Match?.Tier, isBlocked && !noSlot),
            Group = group,
            ChanceText = chance is { } c ? (c * 100).ToString(c < 0.1 ? "0.0" : "0", CultureInfo.InvariantCulture) + "%" : "—",
            ChanceSort = chance ?? -1,
            WeightText = top.Weight is { } w ? w.ToString(CultureInfo.InvariantCulture) : "?",
            WeightSort = top.Weight ?? 0,
            RowOpacity = isBlocked || available.Count == 0 ? 0.45 : 1,
            LadderKey = targets == null ? null : top.LadderKey,
            IsTarget = targets?.Contains(top.LadderKey) == true,
            IsNormalOnly = normalOnly?.Contains(top.LadderKey) == true,
            // Shared threshold or "this tier and better", from tiers available on ilvl.
            TierChoices = targets == null || available.Count < 2 ? [] :
                [new TierChoice(0, Strings.Affix_TierAnyThreshold),
                    .. available.Select(m => new TierChoice(m.Tier,
                    m.Tier == best.Tier ? $"T{m.Tier}: {CraftLocal.Text(m)}" : UiText.Format(Strings.Affix_TierOrBetter, m.Tier, CraftLocal.Text(m))))],
            SelectedTier = tierPick.GetValueOrDefault(top.LadderKey),
            // Best tier on ilvl green, 1-2 below yellow, the item's own tier bold.
            Tiers = ladder.Select(m => new CraftTierRow(
                UiText.Format(Strings.Affix_TierTooltip, m.Tier, m.Level, (m.Weight is { } mw ? mw.ToString(CultureInfo.InvariantCulture) : "?")) +
                (onItem?.Match?.Tier == m.Tier ? Strings.Affix_TierOnItem : ""),
                $"{CraftLocal.Name(m)}: {CraftLocal.Text(m)}", m.Level <= ilvl ? 1 : 0.45,
                m.Level > ilvl || available.Count == 0 ? CraftColors.LowText
                    : m.Tier == best.Tier ? CraftColors.BestText : m.Tier - best.Tier <= 2 ? CraftColors.NearText : CraftColors.LowText,
                onItem?.Match?.Tier == m.Tier ? FontWeights.SemiBold : FontWeights.Normal)).ToList(),
        };
    }

    private static string Note(string range, int? onItem, bool familyTaken) =>
        string.Join(" · ", new[]
        {
            range,
            onItem is { } tier ? UiText.Format(Strings.Affix_NoteOnItem, tier) : "",
            familyTaken && onItem == null ? Strings.Affix_NoteFamilyTaken : "",
        }.Where(s => s.Length > 0));

    public static CraftRow OtherRow(List<AffixMod> ladder, int ilvl)
    {
        var top = ladder[0];
        var available = ladder.Where(m => m.Level <= ilvl).ToList();
        var best = available.FirstOrDefault() ?? ladder[^1];
        var category = ModLook.Category(top.Tags, [top.Text]);
        var group = CraftLocal.Group(top.Category);
        return new CraftRow
        {
            Kind = top.Kind,
            Ladder = $"{top.Category}|{top.LadderKey}",
            Text = CraftLocal.Text(best),
            Detail = UiText.Format(Strings.Affix_SpecialSource, group.Label) + (available.Count == 0 ? UiText.Format(Strings.Affix_FromIlvl, ladder[^1].Level) : ""),
            Note = available.Count == 0 ? UiText.Format(Strings.Affix_NoteFromIlvl, ladder[^1].Level) : "",
            CategoryBrush = CraftColors.Category(category),
            CategoryLabel = category.Text(),
            RowOpacity = available.Count > 0 ? 1 : 0.45,
            Group = group,
            Tiers = ladder.Select(m => new CraftTierRow($"T{m.Tier} · ilvl {m.Level}", m.Name.Length > 0 ? $"{CraftLocal.Name(m)}: {CraftLocal.Text(m)}" : CraftLocal.Text(m),
                m.Level <= ilvl ? 1 : 0.45, CraftColors.LowText, FontWeights.Normal)).ToList(),
        };
    }

    // Taken family and slots as for base mods: an essence cannot add a mod of a family the item already has. A plain
    // essence turns a magic item rare (new slots), a perfect one replaces a mod, so only a full rare item lacks a slot.
    public static CraftRow EssenceRow(List<AffixMod> grades, int ilvl, string? normalLadder, IReadOnlySet<string>? targets,
        IReadOnlySet<string> blocked, IReadOnlySet<AffixKind> full, CraftAnalysis? analysis)
    {
        var first = grades[0];
        var category = ModLook.Category(first.Tags, [first.Text]);
        var available = grades.Where(m => m.Level <= ilvl).ToList();
        var onItem = analysis?.Mods.FirstOrDefault(m => m.Mod.Origin == ModOrigin.Essence && m.Match != null && m.Match.LadderKey == first.LadderKey);
        var noSlot = !first.PerfectEssence && analysis?.Item.Rarity == "Rare" && full.Contains(first.Kind);
        var isBlocked = first.SharesFamily(blocked) || noSlot;
        var detail = (normalLadder != null ? Strings.Affix_EssenceAlsoBase : Strings.Affix_EssenceOnly) + " · " +
                     AffixSources.EssenceAction(first.PerfectEssence).Text();
        if (onItem != null)
            detail += UiText.Format(Strings.Affix_OnItem, onItem.Match!.Tier);
        else if (noSlot)
            detail += first.Kind == AffixKind.Prefix ? Strings.Affix_NoFreePrefix : Strings.Affix_NoFreeSuffix;
        else if (isBlocked)
            detail += Strings.Affix_FamilyTaken;
        // The target is the Base ladder of the same mod; an essence-only mod gets its own ladder
        // (other non-Essence sources are never suggested by the next step).
        var targetLadder = normalLadder ?? (grades.Any(m => m.Name.Contains("Essence", StringComparison.Ordinal)) ? first.LadderKey : null);
        return new CraftRow
        {
            Kind = first.Kind,
            Ladder = first.LadderKey,
            Text = CraftLocal.Text(available.LastOrDefault() ?? first),
            Detail = available.Count > 0 ? detail : UiText.Format(Strings.Affix_FromModLevel, detail, first.Level),
            Note = Note(available.Count > 0 ? "" : UiText.Format(Strings.Affix_NoteFromModLevel, first.Level), onItem?.Match?.Tier, isBlocked && !noSlot),
            CategoryBrush = CraftColors.Category(category),
            CategoryLabel = category.Text(),
            RowOpacity = available.Count > 0 && !isBlocked ? 1 : 0.45,
            Group = CraftLocal.Group(first.PerfectEssence ? "perfect_essence" : "essence"),
            IsEssence = true,
            LadderKey = targets == null ? null : targetLadder,
            IsTarget = targetLadder != null && targets?.Contains(targetLadder) == true,
            SourceOptions = AffixSources.Essences(grades).ToList(),
            Tiers = grades.Select(m => new CraftTierRow(UiText.Format(Strings.Affix_EssenceGrade, GameNames.Of(m.Name), m.Level), CraftLocal.Text(m), m.Level <= ilvl ? 1 : 0.45,
                CraftColors.LowText, FontWeights.Normal)).ToList(),
        };
    }
}
