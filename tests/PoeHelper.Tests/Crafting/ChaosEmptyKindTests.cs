using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

public class ChaosEmptyKindTests
{
    private readonly AmuletLab _lab = new(5);

    // Chaos removes a mod of any kind and adds a mod of any kind: an empty side of the item is no reason to skip it.
    [Theory]
    [InlineData(AffixKind.Prefix, "to Fire Resistance")]
    [InlineData(AffixKind.Suffix, "to maximum Life")]
    public void ChaosReachesTargetOfEmptyKind(AffixKind present, string targetText)
    {
        var target = AmuletLab.Target(targetText);
        var item = _lab.RareOfTwoExalts(i => i.Mods.Count == 4 && AmuletLab.Reached(i, target) == 0);
        item = item with { Mods = item.Mods.Where(m => m.Kind == present).ToList() };
        Assert.NotEmpty(item.Mods);

        var chaos = NextStep.Evaluate(AmuletLab.Analyze(item), target).First(r => r.Label == "Chaos Orb");

        Assert.Null(chaos.Unavailable);
        Assert.True(chaos.Good > 0, $"Good {chaos.Good}");
    }

    [Theory]
    [InlineData(AffixKind.Prefix, "to Fire Resistance")]
    [InlineData(AffixKind.Suffix, "to maximum Life")]
    public void ChaosReachesTargetWhenOtherKindIsFullWithAFracture(AffixKind present, string targetText)
    {
        var target = AmuletLab.Target(targetText);
        var pool = AmuletLab.Pool.Normal.Where(m => m.Kind == present && m.Level <= AmuletLab.ItemLevel && m.Weight != null)
            .GroupBy(m => string.Join(",", m.Families)).Select(g => g.First()).Take(3).ToList();
        var mods = pool.Select((m, i) => new CraftMod(m.Kind, i == 0 ? ModOrigin.Fractured : ModOrigin.Normal, m.Name, m.Tier, [], [m.Text])).ToList();
        var item = _lab.White with { Rarity = "Rare", Mods = mods };

        var steps = NextStep.Evaluate(AmuletLab.Analyze(item), target);
        var chaos = steps.First(r => r.Label == "Chaos Orb");

        Assert.Null(chaos.Unavailable);
        Assert.True(chaos.Good > 0, $"Good {chaos.Good}");
    }
}
