namespace PoeHelper.App.ViewModels.Craft;

public sealed record UpgradeRow(string Label, string Brief, string Detail, string Gain, string Ladder, bool CanTarget);

public sealed record UpgradeTile(string Label, string Value, string Tip);

// The texts of the DPS upgrade section: summary tiles, one line per affix with its details on demand.
public static class UpgradeRowFactory
{
    public static string Note(UpgradeReport report) =>
        report.Corrupted ? Strings.Upgrade_Corrupted : report.Options.Count == 0 ? Strings.Upgrade_Nothing : "";

    public static IReadOnlyList<UpgradeTile> Tiles(UpgradeReport report)
    {
        var tiles = new List<UpgradeTile> { new(Strings.Upgrade_TileCurrent, Dps(report.Current), Strings.Upgrade_TileCurrentTip) };
        if (report.DivineMax - report.Current >= 0.5)
            tiles.Add(new(Strings.Upgrade_TileDivine, Dps(report.DivineMax), Strings.Upgrade_TileDivineTip));
        if (report.Ceiling is { } ceiling)
            tiles.Add(new(Strings.Upgrade_TileCeiling, Dps(ceiling.Dps),
                UiText.Format(Strings.Upgrade_TileCeilingTip, string.Join("\n", ceiling.Mods.Select(m => $"{Short(m)}: {CraftLocal.Text(m)}")))));
        if (report.Quality is { } quality)
            tiles.Add(new(Strings.Upgrade_TileQuality, Gain(quality.Gain),
                UiText.Format(Strings.Upgrade_Quality, quality.Current, quality.Whetstones, quality.Gain)));
        if (report.Runes.Count > 0)
            tiles.Add(new(Strings.Upgrade_TileRune, Gain(report.Runes[0].Gain), UiText.Format(Strings.Upgrade_Runes, string.Join("\n",
                report.Runes.Select(r => UiText.Format(Strings.Upgrade_Rune, GameNames.Of(r.Rune.Name), r.Gain))))));
        return tiles;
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
        var brief = new List<string> { WayShort(option) };
        if (option.Odds is { } odds)
            brief.Add(UiText.Format(Strings.Upgrade_OddsShort, GameNames.Of(Orb(odds.Currency)), odds.Ladder * 100));
        if (option.Essence is { } essence)
            brief.Add(UiText.Format(Strings.Upgrade_OrEssence, GameNames.Of(essence.Name)));
        if (metric != DpsMetric.Total && Math.Abs(option.TotalGain - option.AverageGain) >= 0.5)
            brief.Add(UiText.Format(Strings.Upgrade_TotalChange, option.TotalGain));
        var details = new List<string> { Way(option) };
        if (option.Removal is { } removal)
            details.Add(Removal(removal, mod.Kind));
        if (option.Odds is { } full)
            details.Add(Odds(full, mod.Tier));
        var gain = UiText.Format(Strings.Upgrade_Gain, option.AverageGain, option.MaxGain);
        return new UpgradeRow(label, string.Join(" · ", brief), string.Join("\n", details), gain, mod.LadderKey, !targets.Contains(mod.LadderKey));
    }

    private static string WayShort(UpgradeOption option)
    {
        var prefix = option.Mod.Kind == AffixKind.Prefix;
        return option.Way switch
        {
            UpgradeWay.FreeSlot => prefix ? Strings.Upgrade_FreePrefix : Strings.Upgrade_FreeSuffix,
            UpgradeWay.Essence => Strings.Upgrade_EssenceShort,
            UpgradeWay.PerfectEssence => UiText.Format(Strings.Upgrade_AnyOf, option.Replaces.Count),
            _ when option.Replaces.Count > 1 => UiText.Format(Strings.Upgrade_AnyOf, option.Replaces.Count),
            _ => UiText.Format(Strings.Upgrade_Instead, Name(option.Replaces[0]), option.Replaces[0].Tier),
        };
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

    private static string Orb(UpgradeCurrency currency) => currency switch
    {
        UpgradeCurrency.Transmutation => "Orb of Transmutation",
        UpgradeCurrency.Augmentation => "Orb of Augmentation",
        UpgradeCurrency.Regal => "Regal Orb",
        _ => "Exalted Orb",
    };

    private static string Odds(SlotOdds odds, int tier)
    {
        var orb = Orb(odds.Currency);
        var text = UiText.Format(Strings.Upgrade_Odds, GameNames.Of(orb), odds.Ladder * 100, tier, odds.BestTier * 100);
        if (odds.OrbTier > 0)
            text += UiText.Format(Strings.Upgrade_OrbOdds, GameNames.Of(CraftCurrencies.Tiered(orb, odds.OrbTier)), odds.OrbBestTier * 100);
        return text + UiText.Format(Strings.Upgrade_PerHit, odds.PerHitGain);
    }

    private static string Dps(double value) => UiText.Format(Strings.Upgrade_TileDps, value);

    private static string Gain(double value) => UiText.Format(Strings.Upgrade_Best, value);

    // An unrevealed desecrated mod has neither a name nor lines yet.
    private static string Text(CraftMod mod) =>
        CraftLocal.Of(mod).Lines is { Count: > 0 } lines ? lines[0] : mod.Name ?? Strings.Upgrade_Unrevealed;

    private static string Name(CraftMod mod) => CraftLocal.Of(mod).Name is { Length: > 0 } name ? name : Text(mod);

    private static string Short(AffixMod mod) => CraftLocal.Name(mod) is { Length: > 0 } name ? name : CraftLocal.Text(mod);
}
