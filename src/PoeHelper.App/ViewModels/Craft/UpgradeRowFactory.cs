namespace PoeHelper.App.ViewModels.Craft;

// The texts of the DPS upgrade section: the summary, quality, runes and ceiling, one row per affix.
public static class UpgradeRowFactory
{
    public static string Summary(UpgradeReport report) =>
        UiText.Format(Strings.Upgrade_Current, report.Current) +
        (report.Corrupted ? Strings.Upgrade_Corrupted
            : (report.DivineMax - report.Current >= 0.5 ? UiText.Format(Strings.Upgrade_Divine, report.DivineMax) : "") +
              (report.Options.Count == 0 ? Strings.Upgrade_Nothing : ""));

    public static string Extras(UpgradeReport report)
    {
        var lines = new List<string>();
        if (report.Ceiling is { } ceiling)
            lines.Add(UiText.Format(Strings.Upgrade_Ceiling, ceiling.Dps, string.Join(", ", ceiling.Mods.Select(Short))));
        if (report.Quality is { } quality)
            lines.Add(UiText.Format(Strings.Upgrade_Quality, quality.Current, quality.Whetstones, quality.Gain));
        if (report.Runes.Count > 0)
            lines.Add(UiText.Format(Strings.Upgrade_Runes, string.Join(", ",
                report.Runes.Select(r => UiText.Format(Strings.Upgrade_Rune, GameNames.Of(r.Rune.Name), r.Gain)))));
        return string.Join("\n", lines);
    }

    public static UpgradeRow Row(UpgradeOption option, DpsMetric metric, IReadOnlySet<string> targets)
    {
        var mod = option.Mod;
        var label = CraftLocal.Text(mod) + mod.Source switch
        {
            AffixSource.Essence => " · " + GameNames.Of(mod.Name),
            AffixSource.Desecrated => " · " + Strings.Upgrade_Desecrated,
            _ => UiText.Format(Strings.Upgrade_Tier, mod.Tier),
        };
        var parts = new List<string> { Way(option) };
        if (option.Removal is { } removal)
            parts.Add(Removal(removal, mod.Kind));
        if (option.Odds is { } odds)
            parts.Add(Odds(odds, mod.Tier));
        if (option.Essence is { } essence)
            parts.Add(UiText.Format(Strings.Upgrade_OrEssence, GameNames.Of(essence.Name)));
        if (metric != DpsMetric.Total && Math.Abs(option.TotalGain - option.AverageGain) >= 0.5)
            parts.Add(UiText.Format(Strings.Upgrade_TotalChange, option.TotalGain));
        var gain = UiText.Format(Strings.Upgrade_Gain, option.AverageGain, option.MaxGain);
        return new UpgradeRow(label, string.Join(" · ", parts), gain, mod.LadderKey, !targets.Contains(mod.LadderKey));
    }

    private static string Way(UpgradeOption option)
    {
        var prefix = option.Mod.Kind == AffixKind.Prefix;
        var replaced = string.Join(", ", option.Replaces.Select(Text));
        return option.Way switch
        {
            UpgradeWay.FreeSlot => prefix ? Strings.Upgrade_FreePrefix : Strings.Upgrade_FreeSuffix,
            UpgradeWay.Essence => Strings.Upgrade_Essence,
            UpgradeWay.PerfectEssence => UiText.Format(Strings.Upgrade_PerfectEssence, option.Replaces.Count),
            UpgradeWay.BetterTier => UiText.Format(Strings.Upgrade_BetterTier, replaced, option.Replaces[0].Tier),
            UpgradeWay.SameFamily => UiText.Format(Strings.Upgrade_SameFamily, replaced),
            _ when option.Replaces.Count > 1 => UiText.Format(prefix ? Strings.Upgrade_ReplaceAnyPrefix : Strings.Upgrade_ReplaceAnySuffix, replaced),
            _ => UiText.Format(prefix ? Strings.Upgrade_ReplacePrefix : Strings.Upgrade_ReplaceSuffix, replaced),
        };
    }

    private static string Removal(Removal removal, AffixKind kind) =>
        UiText.Format(Strings.Upgrade_Annul, removal.Wanted, removal.Removable, removal.RemovableOfKind,
            GameNames.Of(kind == AffixKind.Prefix ? "Omen of Sinistral Annulment" : "Omen of Dextral Annulment"));

    private static string Odds(SlotOdds odds, int tier)
    {
        var orb = odds.Currency switch
        {
            UpgradeCurrency.Transmutation => "Orb of Transmutation",
            UpgradeCurrency.Augmentation => "Orb of Augmentation",
            UpgradeCurrency.Regal => "Regal Orb",
            _ => "Exalted Orb",
        };
        var text = UiText.Format(Strings.Upgrade_Odds, GameNames.Of(orb), odds.Ladder * 100, tier, odds.BestTier * 100);
        if (odds.OrbTier > 0)
            text += UiText.Format(Strings.Upgrade_OrbOdds, GameNames.Of(CraftCurrencies.Tiered(orb, odds.OrbTier)), odds.OrbBestTier * 100);
        return text + UiText.Format(Strings.Upgrade_PerHit, odds.PerHitGain);
    }

    // An unrevealed desecrated mod has neither a name nor lines yet.
    private static string Text(CraftMod mod) =>
        CraftLocal.Of(mod).Lines is { Count: > 0 } lines ? lines[0] : mod.Name ?? Strings.Upgrade_Unrevealed;

    private static string Short(AffixMod mod) => CraftLocal.Name(mod) is { Length: > 0 } name ? name : CraftLocal.Text(mod);
}
