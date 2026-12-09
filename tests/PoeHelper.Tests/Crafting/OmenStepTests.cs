using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

public class OmenStepTests
{
    private readonly AmuletLab _lab = new(5);

    private CraftItem Rare() => _lab.RareOfTwoExalts(i => i.Mods.Count == 4);

    [Fact]
    public void HomogenisingExaltationAddsOnlyModsSharingATag()
    {
        var item = Rare();
        var tags = CraftSim.SameTypeTags(AmuletLab.Analyze(item));
        var step = NextStep.Evaluate(AmuletLab.Analyze(item), AmuletLab.Target("to Spirit"))
            .First(r => r.Label == "Exalted Orb + Homogenising Exaltation");

        for (var i = 0; i < 50; i++)
        {
            var added = AmuletLab.Analyze(_lab.Apply(item, step.Spec!)).Mods[^1];
            Assert.Contains(added.Match!.Tags, tags.Contains);
        }
    }

    [Theory]
    [InlineData("Exalted Orb + Homogenising Exaltation + Sinistral Exaltation", AffixKind.Prefix)]
    [InlineData("Exalted Orb + Homogenising Exaltation + Dextral Exaltation", AffixKind.Suffix)]
    public void HomogenisingExaltationTakesASide(string label, AffixKind kind)
    {
        var target = AmuletLab.Target("to Spirit", "to Fire Resistance");
        StepResult? Step(CraftItem i) => NextStep.Evaluate(AmuletLab.Analyze(i), target).FirstOrDefault(r => r.Label == label);
        static CraftItem Two(CraftItem i) => i with { Mods = i.Mods.Take(2).ToList() };
        var item = Two(_lab.RareOfTwoExalts(i => Step(Two(i)) != null));
        var tags = CraftSim.SameTypeTags(AmuletLab.Analyze(item));
        var step = Step(item)!;

        for (var i = 0; i < 30; i++)
        {
            var added = AmuletLab.Analyze(_lab.Apply(item, step.Spec!)).Mods[^1];
            Assert.Equal(kind, added.Mod.Kind);
            Assert.Contains(added.Match!.Tags, tags.Contains);
        }
    }

    [Fact]
    public void GreaterAnnulmentRemovesTwoMods()
    {
        var item = Rare();
        var step = NextStep.Evaluate(AmuletLab.Analyze(item), AmuletLab.Target("to Spirit"))
            .First(r => r.Label == "Orb of Annulment + Greater Annulment");

        Assert.Equal(item.Mods.Count - 2, _lab.Apply(item, step.Spec!).Mods.Count);
    }

    [Theory]
    [InlineData("Orb of Alchemy + Sinistral Alchemy", AffixKind.Prefix)]
    [InlineData("Orb of Alchemy + Dextral Alchemy", AffixKind.Suffix)]
    public void AlchemyOmenFillsItsKind(string label, AffixKind kind)
    {
        var step = NextStep.Evaluate(AmuletLab.Analyze(_lab.White), AmuletLab.Target("to Spirit")).First(r => r.Label == label);

        var rare = _lab.Apply(_lab.White, step.Spec!);

        Assert.Equal("Rare", rare.Rarity);
        Assert.Equal(3, rare.Mods.Count(m => m.Kind == kind));
        Assert.Equal(4, rare.Mods.Count);
    }

    [Theory]
    [InlineData("Preserved Collarbone + Sinistral Necromancy + Abyssal Echoes", AffixKind.Prefix)]
    [InlineData("Preserved Collarbone + Dextral Necromancy + Abyssal Echoes", AffixKind.Suffix)]
    public void NecromancyStacksWithAbyssalEchoes(string label, AffixKind kind)
    {
        var rare = Rare();
        var item = rare with { Mods = rare.Mods.Take(1).ToList() };
        var steps = NextStep.Evaluate(AmuletLab.Analyze(item), AmuletLab.Target("to Spirit", "to Fire Resistance"));
        var echo = steps.First(r => r.Label == label);
        var plain = steps.First(r => r.Label == label.Replace(" + Abyssal Echoes", "", StringComparison.Ordinal));

        Assert.Equal(kind, echo.Spec!.Only);
        Assert.True(echo.Spec.Echo);
        Assert.True(echo.Good >= plain.Good);
    }

    [Fact]
    public void WhittlingCandidatesAreTheLowestLevelMods()
    {
        var analysis = AmuletLab.Analyze(Rare());
        var lowest = analysis.Mods.Min(m => m.Match?.Level ?? 0);

        var picked = CraftSim.RemovalCandidates(analysis, RemoveRule.Lowest);

        Assert.NotEmpty(picked);
        Assert.All(picked, i => Assert.Equal(lowest, analysis.Mods[i].Match?.Level ?? 0));
        Assert.Equal(analysis.Mods.Count(m => (m.Match?.Level ?? 0) == lowest), picked.Count);
    }
}
