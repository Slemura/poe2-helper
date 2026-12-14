using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

// A rare Cannonade Crossbow: 20% quality, a 36% physical rune, Vicious (109% phys), Polished (11-20 phys), Icy (11-18 cold)
// and three suffixes that add no damage. Physical 100-323, cold 11-18, 1.65 attacks per second.
public class WeaponUpgradeTests
{
    private static readonly ModPool Pool = TestData.ModPool("Crossbows");

    private static CraftItem Crossbow() =>
        CraftItem.Parse(TestData.Items("poe2").Single(i => i.Name == "rare_20261205_212841_214").Text)!;

    private static double ShownDps => ((100 + 323) / 2.0 + (11 + 18) / 2.0) * 1.65;

    [Fact]
    public void ReadsWeaponProperties()
    {
        var weapon = Crossbow().Weapon!;

        Assert.Equal(20, weapon.Quality);
        Assert.Equal(new Hit(100, 323), weapon.Shown[(int)DamageType.Physical]);
        Assert.Equal(new Hit(11, 18), weapon.Shown[(int)DamageType.Cold]);
        Assert.Equal(1.65, weapon.AttacksPerSecond);
        Assert.Equal(36, weapon.Other.IncreasedPhysical);
    }

    [Fact]
    public void ArmourHasNoWeaponProperties() =>
        Assert.All(TestData.Items("poe2").Select(i => CraftItem.Parse(i.Text)).OfType<CraftItem>()
            .Where(i => !i.ItemClass.Contains("bow", StringComparison.OrdinalIgnoreCase) && !i.ItemClass.Contains("Mace", StringComparison.Ordinal)),
            i => Assert.Null(i.Weapon));

    [Fact]
    public void CurrentDpsMatchesTheTooltip()
    {
        var report = WeaponUpgrades.Evaluate(CraftAnalysis.Create(Crossbow(), Pool), DpsMetric.Total)!;

        Assert.Equal(ShownDps, report.Current, 1);
    }

    [Fact]
    public void BaseSurvivesRemovingTheMods()
    {
        var item = Crossbow();
        var bare = item with { Mods = [] };
        // (100 / ((1 + 0.36 + 1.09) * 1.2) - 11 .. 323 / 2.94 - 20) scaled back by the rune and quality only.
        var expected = ((100 / 2.94 - 11 + (323 / 2.94 - 20)) / 2 * 1.36 * 1.2) * 1.65;

        var report = WeaponUpgrades.Evaluate(CraftAnalysis.Create(bare, Pool), DpsMetric.Total)!;

        Assert.Equal(expected, report.Current, 1);
        Assert.Contains(report.Options, o => o.Way == UpgradeWay.FreeSlot && o.ExaltChance is > 0 and < 1);
    }

    [Fact]
    public void FullPrefixesSwapTheWeakestDamageMod()
    {
        var report = WeaponUpgrades.Evaluate(CraftAnalysis.Create(Crossbow(), Pool), DpsMetric.Total)!;
        var fire = report.Options.Single(o => o.Mod.Source == AffixSource.Normal && o.Mod.Template == "Adds # to # Fire Damage");

        Assert.Equal(UpgradeWay.Replace, fire.Way);
        Assert.Equal("Icy", fire.Replaces!.Name);
        // Item level 62: Incinerating, (56-70) to (84-107) fire; the cold it replaces averages 14.5.
        Assert.Equal("Incinerating", fire.Mod.Name);
        Assert.Equal(((63 + 95.5) / 2 - 14.5) * 1.65, fire.AverageGain, 1);
    }

    [Fact]
    public void LowerTierOfTheSameModIsAnUpgrade()
    {
        var report = WeaponUpgrades.Evaluate(CraftAnalysis.Create(Crossbow(), Pool), DpsMetric.Physical)!;
        var flat = report.Options[0];

        Assert.Equal("Adds # to # Physical Damage", flat.Mod.Template);
        Assert.Equal(UpgradeWay.BetterTier, flat.Way);
        Assert.Equal("Polished", flat.Replaces!.Name);
        // Razor-sharp, (23-35) to (39-59), instead of 11-20, scaled by 109% + 36% increased and 20% quality.
        Assert.Equal("Razor-sharp", flat.Mod.Name);
        Assert.Equal(((29 + 49) / 2.0 - 15.5) * 2.45 * 1.2 * 1.65, flat.AverageGain, 1);
    }

    [Fact]
    public void AttackSpeedTakesASuffixThatAddsNoDamage()
    {
        var report = WeaponUpgrades.Evaluate(CraftAnalysis.Create(Crossbow(), Pool), DpsMetric.Total)!;
        var speed = report.Options.Single(o => o.Mod.Source == AffixSource.Normal && o.Mod.Template == "#% increased Attack Speed");

        Assert.Equal(UpgradeWay.Replace, speed.Way);
        Assert.Equal(AffixKind.Suffix, speed.Replaces!.Kind);
        Assert.Equal(ShownDps * 0.18, speed.AverageGain, 1);
        Assert.Equal(ShownDps * 0.19, speed.MaxGain, 1);
    }

    [Fact]
    public void DivineCeilingUsesTheTopOfEveryRange()
    {
        var report = WeaponUpgrades.Evaluate(CraftAnalysis.Create(Crossbow(), Pool), DpsMetric.Total)!;

        Assert.True(report.DivineMax > report.Current);
    }
}
