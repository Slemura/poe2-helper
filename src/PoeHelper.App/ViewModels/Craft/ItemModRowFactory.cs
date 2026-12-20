using System.Windows.Media;
using static PoeHelper.App.Formatting.CraftText;

namespace PoeHelper.App.ViewModels.Craft;

// Mods of the item card: tier chip, origin chip, tier dots, roll quality and the target mark.
public static class ItemModRowFactory
{
    public static List<CraftModRow> Frame(List<CraftModRow> rows, AffixKind kind, int max, CraftAnalysis? analysis)
    {
        var mods = rows.Where(r => r.Kind == kind).ToList();
        var free = Math.Max(0, max - mods.Count);
        var (detail, tooltip) = analysis != null ? FreeSlotHint(analysis, kind) : ("", null);
        // Only the first free slot tells what may roll there.
        return mods.Concat(Enumerable.Range(0, free)
            .Select(i => new CraftModRow
            {
                Kind = kind,
                Lines = [Strings.Item_Free],
                Detail = i == 0 ? detail : "",
                IsEmpty = true,
                Opacity = 0.8,
                ToolTip = tooltip ?? (kind == AffixKind.Prefix ? Strings.Item_FreePrefix : Strings.Item_FreeSuffix),
            })).ToList();
    }

    /// <summary>
    public static (string Detail, string? ToolTip) FreeSlotHint(CraftAnalysis analysis, AffixKind kind)
    {
        var ilvl = analysis.Item.ItemLevel > 0 ? analysis.Item.ItemLevel : 100;
        var blocked = analysis.BlockedFamilies;
        var ladders = analysis.Pool.Normal
            .Where(m => m.Kind == kind && m.Level <= ilvl && m.Weight != null && !m.SharesFamily(blocked))
            .GroupBy(m => m.LadderKey)
            .Select(g => (Text: ShortTemplate(CraftLocal.Template(g.First())), Weight: (double)g.Sum(m => m.Weight!.Value)))
            .OrderByDescending(x => x.Weight).ToList();
        if (ladders.Count == 0)
            return (Strings.Item_NothingRolls, null);
        var total = ladders.Sum(x => x.Weight);
        var top = ladders[0];
        var detail = UiText.Format(Strings.Item_Variants, ladders.Count,
            Plural(ladders.Count, Strings.Plural_VariantOne, Strings.Plural_VariantFew, Strings.Plural_VariantMany), top.Text, Percent(top.Weight / total));
        var tooltip = Strings.Item_RollsByOrb + (kind == AffixKind.Prefix ? Strings.Item_Prefixes : Strings.Item_Suffixes) + "):\n" +
                      string.Join("\n", ladders.Take(6).Select(x => $"{Percent(x.Weight / total),6}  {x.Text}")) +
                      (ladders.Count > 6 ? UiText.Format(Strings.Item_More, ladders.Count - 6) : "") +
                      Strings.Item_ClickFilters + (kind == AffixKind.Prefix ? Strings.Item_Prefixes : Strings.Item_Suffixes);
        return (detail, tooltip);
    }

    public static CraftModRow ModRow(ModInfo info, IReadOnlySet<string> targets, IReadOnlySet<string> normalOnly,
        IReadOnlyDictionary<string, int> tierPick, IReadOnlyDictionary<string, double> minValues)
    {
        var mod = info.Mod;
        var category = ModLook.Category(mod.Tags, mod.Lines);
        var categoryBrush = CraftColors.Category(category);
        var roll = ModLook.RollQuality(mod.Lines);
        var (originLabel, originFill, originFore) = Origin(mod.Origin, info.Match?.Alloy == true);
        var tooltip = UiText.Format(Strings.Item_Category, category.Text()) +
                      (roll is { } q ? UiText.Format(Strings.Item_Roll, Percent(q)) : "");
        var shown = CraftLocal.Of(mod);
        var lines = shown.Lines.Count > 0 ? shown.Lines : (IReadOnlyList<string>)[Strings.Item_Hidden];

        string chip;
        Brush fill, fore;
        var detail = GameNames.Of(shown.Name ?? "");
        IReadOnlyList<TierDot> dots = [];
        string? tierTip = null;
        if (mod.Name == null)
            (chip, fill, fore) = ("?", CraftColors.LowFill, CraftColors.LowText);
        else if (info.Match?.Source == AffixSource.Essence)
            (chip, fill, fore) = (info.Match.Alloy ? Strings.Item_AlloyBadge : Strings.Item_EssenceBadge, CraftColors.EssenceFill, CraftColors.EssenceText);
        else if (info.Match == null || info.TierCount == null)
        {
            var t = mod.Tier;
            (chip, fill, fore) = (t is { } n ? $"T{n}" : "—", CraftColors.LowFill, CraftColors.LowText);
        }
        else
        {
            var tier = info.Match.Tier;
            var count = info.TierCount.Value;
            var best = info.BestTierAtIlvl ?? tier;
            chip = $"T{tier}";
            (fill, fore) = tier <= best ? (CraftColors.BestFill, CraftColors.BestText)
                : tier - best <= 2 ? (CraftColors.NearFill, CraftColors.NearText)
                : (CraftColors.LowFill, CraftColors.LowText);
            // Worst tier on the left, T1 on the right: filled up to the current, then available on ilvl, then locked.
            dots = Enumerable.Range(1, count).Reverse()
                .Select(k => k == tier ? new TierDot(fore, 9)
                    : k > tier ? new TierDot(fore, 6)
                    : k >= best ? new TierDot(CraftColors.DotOpen, 6)
                    : new TierDot(CraftColors.DotLocked, 6)).ToList();
            tierTip = UiText.Format(Strings.Item_TierOf, tier, count) +
                      (best < tier ? UiText.Format(Strings.Item_BestAtIlvlUpTo, best) : Strings.Item_BestAtIlvl) +
                      (best > 1 ? UiText.Format(Strings.Item_BetterTiersHigher, best - 1) : "");
        }
        if (roll is { } r)
            detail += (detail.Length > 0 ? " · " : "") + UiText.Format(Strings.Item_RollShort, Percent(r));

        // Top-N threshold counts from the best tier on ilvl.
        var ladder = info.Match?.LadderKey;
        Brush targetBrush = Brushes.Transparent;
        string? targetTip = null;
        if (ladder != null && targets.Contains(ladder) && mod.Origin == ModOrigin.Desecrated && normalOnly.Contains(ladder))
        {
            targetBrush = CraftColors.NearText;
            targetTip = Strings.Item_DesecratedNotCounted;
        }
        else if (ladder != null && targets.Contains(ladder))
        {
            var pick = tierPick.GetValueOrDefault(ladder);
            var reached = info.TierCount == null ||
                          (pick == 0 || info.Match!.Tier <= pick);
            targetBrush = reached ? CraftColors.BestText : CraftColors.NearText;
            targetTip = reached ? Strings.Item_TargetMet
                : UiText.Format(Strings.Item_TargetBelowPick, pick);
            // Tier passes but the value is below the threshold: Divine Orb.
            if (reached && minValues.TryGetValue(ladder, out var min) && DivineOdds.FirstRoll(mod.Lines) is { } value)
            {
                if (value.Hi < min)
                    (targetBrush, targetTip) = (CraftColors.NearText, UiText.Format(Strings.Item_TargetMaxBelow, value.Hi, min));
                else if (value.Value < min)
                    (targetBrush, targetTip) = (CraftColors.NearText, UiText.Format(Strings.Item_TargetValueBelow, value.Value, min));
            }
        }

        return new CraftModRow
        {
            Kind = mod.Kind,
            Lines = lines,
            Detail = detail,
            ToolTip = tooltip,
            CategoryBrush = categoryBrush,
            ValueBrush = categoryBrush,
            ChipText = chip,
            ChipFill = fill,
            ChipForeground = fore,
            Roll = roll,
            OriginLabel = originLabel,
            OriginFill = originFill,
            OriginForeground = originFore,
            TierDots = dots,
            TierToolTip = tierTip,
            TargetBrush = targetBrush,
            TargetToolTip = targetTip,
            Ladder = ladder,
            FromEssence = mod.Origin == ModOrigin.Essence,
        };
    }

    private static (string Label, Brush Fill, Brush Foreground) Origin(ModOrigin origin, bool alloy) => origin switch
    {
        ModOrigin.Essence => (alloy ? Strings.Origin_Alloy : Strings.Origin_Essence, CraftColors.EssenceFill, CraftColors.EssenceText),
        ModOrigin.Desecrated => (Strings.Origin_Desecrated, CraftColors.DesecrationFill, CraftColors.DesecrationText),
        ModOrigin.Fractured => (Strings.Origin_Fractured, CraftColors.FracturedFill, CraftColors.FracturedText),
        _ => ("", Brushes.Transparent, Brushes.Transparent),
    };
}
