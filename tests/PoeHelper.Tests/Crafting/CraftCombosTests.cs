using PoeHelper.Tests.Golden;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

public class CraftCombosTests
{
    private readonly AmuletLab _lab = new(5);

    [Fact]
    public void EveryOmenIsInAComputedCombination()
    {
        var used = CraftCombos.All.Where(c => c.Computed).SelectMany(c => c.Omens).ToHashSet();

        Assert.All(CraftCombos.Omens, o => Assert.Contains(o, used));
    }

    [Fact]
    public void CombinationsHaveOneOmenPerRoleAndUniqueLabels()
    {
        Assert.All(CraftCombos.All, c => Assert.Equal(c.Omens.Count, c.Omens.Select(o => o.Role).Distinct().Count()));
        Assert.All(CraftCombos.Currencies, currency =>
        {
            var labels = CraftCombos.For(currency).Select(c => c.Label("X")).ToList();
            Assert.Equal(labels.Count, labels.Distinct().Count());
            Assert.Equal("X", labels[0]);
        });
    }

    [Theory]
    [InlineData(ComboCurrency.Exalted, "X + Greater Exaltation + Sinistral Exaltation", ComboStatus.Computed)]
    [InlineData(ComboCurrency.Exalted, "X + Homogenising Exaltation + Dextral Exaltation", ComboStatus.Computed)]
    [InlineData(ComboCurrency.Exalted, "X + Homogenising Exaltation + Greater Exaltation", ComboStatus.Unverified)]
    [InlineData(ComboCurrency.Chaos, "X + Whittling + Sinistral Erasure", ComboStatus.Unverified)]
    [InlineData(ComboCurrency.Annulment, "X + Greater Annulment + Dextral Annulment", ComboStatus.Computed)]
    [InlineData(ComboCurrency.Annulment, "X + Light + Greater Annulment", ComboStatus.Pointless)]
    [InlineData(ComboCurrency.Bone, "X + Omen of the Liege + Sinistral Necromancy + Abyssal Echoes", ComboStatus.Computed)]
    [InlineData(ComboCurrency.Regal, "X + Homogenising Coronation + Sinistral Coronation", ComboStatus.Computed)]
    public void CombinationStatus(ComboCurrency currency, string label, ComboStatus status) =>
        Assert.Equal(status, CraftCombos.For(currency).Single(c => c.Label("X") == label).Status);

    [Fact]
    public void GreaterExaltationWithDextralAddsTwoSuffixes()
    {
        var item = _lab.RareOfTwoExalts(i => i.Mods.Count == 4);
        item = item with { Mods = item.Mods.Where(m => m.Kind == AffixKind.Prefix).ToList() };
        var step = NextStep.Evaluate(AmuletLab.Analyze(item), AmuletLab.Target("to Fire Resistance"))
            .First(r => r.Label == "Exalted Orb + Greater Exaltation + Dextral Exaltation");

        for (var i = 0; i < 20; i++)
        {
            var after = _lab.Apply(item, step.Spec!);
            Assert.Equal(item.Mods.Count + 2, after.Mods.Count);
            Assert.All(after.Mods.Skip(item.Mods.Count), m => Assert.Equal(AffixKind.Suffix, m.Kind));
        }
    }

    [Fact]
    public void GreaterAnnulmentWithSinistralRemovesTwoPrefixes()
    {
        var item = _lab.RareOfTwoExalts(i => i.Mods.Count(m => m.Kind == AffixKind.Prefix) >= 2);
        var suffixes = item.Mods.Count(m => m.Kind == AffixKind.Suffix);
        var step = NextStep.Evaluate(AmuletLab.Analyze(item), AmuletLab.Target("to Spirit"))
            .First(r => r.Label == "Orb of Annulment + Greater Annulment + Sinistral Annulment");

        var after = _lab.Apply(item, step.Spec!);

        Assert.Equal(item.Mods.Count - 2, after.Mods.Count);
        Assert.Equal(suffixes, after.Mods.Count(m => m.Kind == AffixKind.Suffix));
    }

    [Fact]
    public void LordOmenWithNecromancyRevealsThatSide()
    {
        const string label = "Preserved Collarbone + Omen of the Blackblooded + Dextral Necromancy";
        var target = NextStepGoldenTests.TargetFor("spirit-lord-quality");
        StepResult? Step(CraftItem i) => NextStep.Evaluate(AmuletLab.Analyze(i), target).FirstOrDefault(r => r.Label == label);
        var item = _lab.RareOfTwoExalts(i => Step(i) != null);
        var spec = Step(item)!.Spec!;

        for (var i = 0; i < 20; i++)
        {
            var sim = CraftSim.Apply(AmuletLab.Analyze(item), spec, _lab.Rng);
            Assert.Equal(AffixKind.Suffix, sim.Item.Mods[sim.RevealIndex!.Value].Kind);
            Assert.All(sim.RevealOptions!, m => Assert.Equal(AffixKind.Suffix, m.Kind));
        }
    }
}
