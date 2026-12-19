using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

// A rare Cannonade Crossbow, item level 62: 20% quality, two sockets with a 36% physical rune, Vicious (109% phys),
// Polished (11-20 phys), Icy (11-18 cold) and three suffixes that add no damage. Physical 100-323, cold 11-18, 1.65 APS.
public class WeaponUpgradeTests
{
    private static readonly ModPool Pool = TestData.ModPool("Crossbows");
    private static readonly DpsView Total = new(DpsMetric.Total);

    internal static CraftItem Crossbow() =>
        CraftItem.Parse(TestData.Items("poe2").Single(i => i.Name == "rare_20261205_212841_214").Text)!;

    private static double ShownDps => ((100 + 323) / 2.0 + (11 + 18) / 2.0) * 1.65;

    private static UpgradeReport Report(CraftItem item, DpsView? view = null, IReadOnlySet<string>? targets = null) =>
        WeaponUpgrades.Evaluate(CraftAnalysis.Create(item, Pool), view ?? Total, targets)!;

    private static UpgradeOption Normal(UpgradeReport report, string template) =>
        report.Options.Single(o => o.Mod.Source == AffixSource.Normal && o.Mod.Template == template);

    [Fact]
    public void ReadsWeaponProperties()
    {
        var weapon = Crossbow().Weapon!;

        Assert.Equal(20, weapon.Quality);
        Assert.Equal(new Hit(100, 323), weapon.Shown[(int)DamageType.Physical]);
        Assert.Equal(new Hit(11, 18), weapon.Shown[(int)DamageType.Cold]);
        Assert.Equal(1.65, weapon.AttacksPerSecond);
        Assert.Equal(5, weapon.CritChance);
        Assert.Equal(2, weapon.Sockets);
        Assert.Equal(36, weapon.Other[WeaponStat.IncreasedPhysical]);
    }

    [Fact]
    public void ArmourHasNoWeaponProperties() =>
        Assert.All(TestData.Items("poe2").Select(i => CraftItem.Parse(i.Text)).OfType<CraftItem>()
            .Where(i => !i.ItemClass.Contains("bow", StringComparison.OrdinalIgnoreCase) && !i.ItemClass.Contains("Mace", StringComparison.Ordinal)),
            i => Assert.Null(i.Weapon));

    [Fact]
    public void ReducedIsNegative() =>
        Assert.Equal(-10, WeaponEffect.Of(["10(8-12)% reduced Attack Speed"], RollPick.Current)[WeaponStat.IncreasedSpeed]);

    [Fact]
    public void CurrentDpsMatchesTheTooltip() => Assert.Equal(ShownDps, Report(Crossbow()).Current, 1);

    [Fact]
    public void BaseSurvivesRemovingTheMods()
    {
        // (100 / ((1 + 0.36 + 1.09) * 1.2) - 11 .. 323 / 2.94 - 20) scaled back by the rune and quality only.
        var expected = (100 / 2.94 - 11 + (323 / 2.94 - 20)) / 2 * 1.36 * 1.2 * 1.65;

        var report = Report(Crossbow() with { Mods = [] });

        Assert.Equal(expected, report.Current, 1);
    }

    [Fact]
    public void NewBaseKeepsOnlyTheBaseDamage()
    {
        var bare = new WeaponDps(Crossbow().Weapon!).Bare();
        var expected = (100 / 2.94 - 11 + (323 / 2.94 - 20)) / 2 * 1.65;

        Assert.Equal(expected, new WeaponDps(bare).Of(WeaponEffect.None, Total), 1);
    }

    [Fact]
    public void FullPrefixesSwapTheWeakestDamageMod()
    {
        var fire = Normal(Report(Crossbow()), "Adds # to # Fire Damage");

        Assert.Equal(UpgradeWay.Replace, fire.Way);
        Assert.Equal("Icy", Assert.Single(fire.Replaces).Name);
        // Item level 62: Incinerating, (56-70) to (84-107) fire; the cold it replaces averages 14.5.
        Assert.Equal("Incinerating", fire.Mod.Name);
        Assert.Equal(((63 + 95.5) / 2 - 14.5) * 1.65, fire.AverageGain, 1);
        Assert.Equal(new Removal(1, 6, 3), fire.Removal);
        Assert.Equal(UpgradeCurrency.Exalted, fire.Odds!.Currency);
    }

    [Fact]
    public void LowerTierOfTheSameModIsAnUpgrade()
    {
        var flat = Report(Crossbow(), new DpsView(DpsMetric.Physical)).Options[0];

        Assert.Equal("Razor-sharp", flat.Mod.Name);
        Assert.Equal(UpgradeWay.BetterTier, flat.Way);
        Assert.Equal("Polished", Assert.Single(flat.Replaces).Name);
        Assert.Equal(((29 + 49) / 2.0 - 15.5) * 2.45 * 1.2 * 1.65, flat.AverageGain, 1);
    }

    [Fact]
    public void BestTierOddsAreNarrowerThanTheLadderAndPerfectExaltRaisesThem()
    {
        var odds = Report(Crossbow(), new DpsView(DpsMetric.Physical)).Options[0].Odds!;

        Assert.InRange(odds.BestTier, double.Epsilon, odds.Ladder - double.Epsilon);
        Assert.Equal(2, odds.OrbTier);
        Assert.True(odds.OrbBestTier > odds.BestTier);
        Assert.InRange(odds.PerHitGain, 0, Report(Crossbow(), new DpsView(DpsMetric.Physical)).Options[0].AverageGain);
    }

    [Fact]
    public void SuffixesAddingNoDamageAreAllFineToLose()
    {
        var speed = Normal(Report(Crossbow()), "#% increased Attack Speed");

        Assert.Equal(UpgradeWay.Replace, speed.Way);
        Assert.Equal(3, speed.Replaces.Count);
        Assert.Equal(new Removal(3, 6, 3), speed.Removal);
        Assert.Equal(ShownDps * 0.18, speed.AverageGain, 1);
        Assert.Equal(ShownDps * 0.19, speed.MaxGain, 1);
    }

    [Fact]
    public void TargetsAreNeverReplaced()
    {
        var item = Crossbow();
        var analysis = CraftAnalysis.Create(item, Pool);
        var locust = analysis.Mods.Single(i => i.Mod.Name == "of the Locust").Match!.LadderKey;

        var speed = Normal(Report(item, targets: new HashSet<string> { locust }), "#% increased Attack Speed");

        Assert.DoesNotContain(speed.Replaces, m => m.Name == "of the Locust");
        Assert.Equal(2, speed.Replaces.Count);
    }

    [Fact]
    public void PlainEssencesNeedAMagicItem()
    {
        Assert.DoesNotContain(Report(Crossbow()).Options, o => o.Mod.Source == AffixSource.Essence && !o.Mod.PerfectEssence);

        var magic = Crossbow() with { Rarity = "Magic", Mods = Crossbow().Mods.Take(1).ToList() };
        var report = Report(magic);
        var flat = Normal(report, "Adds # to # Physical Damage");

        Assert.Equal(UpgradeCurrency.Regal, flat.Odds!.Currency);
        Assert.Equal("Greater Essence of Abrasion", flat.Essence?.Name);
        Assert.DoesNotContain(report.Options, o => o.Way == UpgradeWay.Essence && o.Mod.Text == flat.Mod.Text);
        Assert.Equal(UpgradeCurrency.Augmentation, Normal(report, "#% increased Attack Speed").Odds!.Currency);
    }

    [Fact]
    public void WhiteItemTakesTransmutation() =>
        Assert.All(Report(Crossbow() with { Rarity = "Normal", Mods = [] }).Options.Where(o => o.Odds != null),
            o => Assert.Equal(UpgradeCurrency.Transmutation, o.Odds!.Currency));

    [Fact]
    public void CorruptedItemCannotChange()
    {
        var report = Report(Crossbow() with { Corrupted = true });

        Assert.True(report.Corrupted);
        Assert.Empty(report.Options);
        Assert.Equal(report.Current, report.DivineMax);
    }

    [Fact]
    public void ElementalViewShowsWhatTheWholeDamageLoses()
    {
        var fire = Normal(Report(Crossbow(), new DpsView(DpsMetric.Elemental)), "Adds # to # Fire Damage");

        // Vicious and Polished add no elemental damage; losing Polished costs the whole damage less.
        Assert.Equal("Polished", Assert.Single(fire.Replaces).Name);
        // +79.25 fire against -15.5 physical scaled by 2.94: the whole damage still gains, less than the elemental.
        Assert.Equal((79.25 - 15.5 * 2.94) * 1.65, fire.TotalGain, 1);
        Assert.True(fire.TotalGain < fire.AverageGain);
    }

    [Fact]
    public void CriticalViewCountsTheWeaponsCrit()
    {
        var crit = Report(Crossbow(), new DpsView(DpsMetric.Critical));

        Assert.Equal(ShownDps * 1.05, crit.Current, 1);
    }

    [Fact]
    public void CharacterViewCountsGlobalAttackMods()
    {
        const string attacks = "#% increased Elemental Damage with Attacks";

        Assert.DoesNotContain(Report(Crossbow()).Options, o => o.Mod.Template == attacks);
        Assert.Contains(Report(Crossbow(), new DpsView(DpsMetric.Elemental, Character: true)).Options, o => o.Mod.Template == attacks);
    }

    [Fact]
    public void QualityBelowTheCapIsWorthWhetstones()
    {
        Assert.Null(Report(Crossbow()).Quality);

        var text = TestData.Items("poe2").Single(i => i.Name == "rare_20261205_212841_214").Text.Replace("Quality: +20%", "Quality: +10%");
        var quality = Report(CraftItem.Parse(text)!).Quality!;

        Assert.Equal(10, quality.Whetstones);
        Assert.True(quality.Gain > 0);
    }

    [Fact]
    public void RunesForTheSockets()
    {
        var runes = Report(Crossbow()).Runes;

        Assert.NotEmpty(runes);
        Assert.True(runes[0].Gain >= runes[^1].Gain);
    }

    [Fact]
    public void CeilingBeatsTheItemWithDifferentFamilies()
    {
        var report = Report(Crossbow());
        var ceiling = report.Ceiling!;

        Assert.True(ceiling.Dps > report.Current);
        Assert.InRange(ceiling.Mods.Count(m => m.Kind == AffixKind.Prefix), 1, 3);
        Assert.InRange(ceiling.Mods.Count(m => m.Kind == AffixKind.Suffix), 0, 3);
        Assert.Equal(ceiling.Mods.Count, ceiling.Mods.SelectMany(m => m.Families).Distinct().Count());
    }

    [Fact]
    public void ElementalCeilingTakesAttackSpeed() =>
        Assert.Contains(Report(Crossbow(), new DpsView(DpsMetric.Elemental)).Ceiling!.Mods, m => m.Template == "#% increased Attack Speed");

    [Fact]
    public void DivineCeilingUsesTheTopOfEveryRange() => Assert.True(Report(Crossbow()).DivineMax > Report(Crossbow()).Current);
}
