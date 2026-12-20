using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

// Alloys (Expedition currency) remove a random mod of a rare item and add a guaranteed one, as perfect essences do.
public class AlloyTests
{
    private static readonly ModPool Pool = TestData.ModPool("Crossbows");

    private static AffixMod Alloy(string name) => Pool.Essence.Single(m => m.Name == name);

    private static CraftTarget Target(params string[] ladders) => new(ladders.ToHashSet());

    // Runebinder's, Celestial and the like need mod level 65; the crossbow of the fixture is item level 62.
    private static CraftAnalysis Crossbow() => CraftAnalysis.Create(WeaponUpgradeTests.Crossbow() with { ItemLevel = 82 }, Pool);

    [Fact]
    public void AlloysAreReadFromTheFixtures()
    {
        Assert.Equal(6, Pool.Essence.Count(m => m.Alloy));
        Assert.All(TestData.ModPoolPages().Select(TestData.ModPool).SelectMany(p => p.Essence),
            m => Assert.Equal(m.Name.EndsWith(" Alloy", StringComparison.Ordinal), m.Alloy));
    }

    [Theory]
    [InlineData("Celestial Alloy")]
    [InlineData("Transcendent Alloy")]
    [InlineData("The Runebinder's Alloy")]
    public void RareItemGetsTheAlloyStepAndItsMod(string name)
    {
        var item = Crossbow();
        var alloy = Alloy(name);
        var target = Target(alloy.LadderKey);

        var row = NextStep.Evaluate(item, target).First(r => r.Label == name);
        var after = CraftSim.Apply(item, row.Spec!, new Random(1)).Item;

        Assert.Null(row.Unavailable);
        Assert.Equal(1, row.Good);
        Assert.Equal([name], row.Currencies);
        Assert.Equal(1, NextStep.Reached(CraftAnalysis.Create(after, Pool), target));
        Assert.NotNull(TestData.Price(name));
    }

    [Fact]
    public void CrystallisationOmenProtectsTheOtherKind()
    {
        // On a full item only a suffix can make room for a suffix: one is taken off, so that a prefix may go.
        var full = Crossbow().Item;
        var item = CraftAnalysis.Create(full with { Mods = full.Mods.Where(m => m != full.Mods.Last(x => x.Kind == AffixKind.Suffix)).ToList() }, Pool);
        var prefix = item.Mods.First(m => m.Mod.Kind == AffixKind.Prefix && m.Match != null).Match!;
        var target = Target(Alloy("Transcendent Alloy").LadderKey, prefix.LadderKey);

        var rows = NextStep.Evaluate(item, target).Where(r => r.Spec?.Essence?.Alloy == true).ToList();

        Assert.True(rows.Single(r => r.Label == "Transcendent Alloy").Risk > 0);
        var safe = rows.Single(r => r.Label == "Transcendent Alloy + Dextral Crystallisation");
        Assert.Equal(0, safe.Risk);
        Assert.Equal(["Transcendent Alloy", "Omen of Dextral Crystallisation"], safe.Currencies);
    }

    [Fact]
    public void AlloyTargetIsPlannedWithItsPrice()
    {
        var alloy = Alloy("Celestial Alloy");

        var plan = GoalPlan.Build(Crossbow(), Target(alloy.LadderKey), 1, TestData.Price);

        Assert.Null(plan.Stopped);
        Assert.Contains(plan.Stages, s => s.Choice.Expected.Any(x => x.Currency == alloy.Name));
        Assert.Equal(TestData.Price(alloy.Name)!.Value, plan.Total, 6);
    }

    [Fact]
    public void MagicItemGetsNoAlloyStep()
    {
        var rare = Crossbow().Item;
        var magic = rare with { Rarity = "Magic", Mods = rare.Mods.Take(1).ToList() };

        Assert.DoesNotContain(NextStep.Evaluate(CraftAnalysis.Create(magic, Pool), Target(Alloy("Celestial Alloy").LadderKey)),
            r => r.Spec?.Essence != null);
    }

    // Patch 0.5.0: items can only have 1 crafted modifier at a time.
    [Fact]
    public void SecondCraftedModIsNotOffered()
    {
        var (first, second) = (Alloy("Celestial Alloy"), Alloy("Transcendent Alloy"));
        var target = Target(first.LadderKey, second.LadderKey);
        var row = NextStep.Evaluate(Crossbow(), target).First(r => r.Label == first.Name);
        var item = CraftAnalysis.Create(CraftSim.Apply(Crossbow(), row.Spec!, new Random(1)).Item, Pool);

        var next = NextStep.Evaluate(item, target).First(r => r.Label == second.Name);

        Assert.Equal(Phrase.Of(PhraseKey.CraftedLimit, 1), next.Unavailable);
        Assert.Same(item.Item, CraftSim.Apply(item, new StepSpec(StepAction.Essence, Essence: second), new Random(1)).Item);
        Assert.Equal(1, PlanTargets.MaxTargets(Crossbow(), target));
        Assert.DoesNotContain(WeaponUpgrades.Evaluate(item, new DpsView(DpsMetric.Total))!.Options, o => o.Mod.Source == AffixSource.Essence);
    }

    [Fact]
    public void AstridsCreativityAllowsOneMore()
    {
        var text = TestData.Items("poe2").Single(i => i.Name == "rare_20261205_212841_214").Text;
        var rune = CraftItem.Parse(text + "\n--------\nCan have 1 additional Crafted Modifiers (rune)")! with { ItemLevel = 82 };
        var target = Target(Alloy("Celestial Alloy").LadderKey, Alloy("Transcendent Alloy").LadderKey);

        Assert.Equal(1, CraftItem.Parse(text)!.MaxCrafted);
        Assert.Equal(2, rune.MaxCrafted);
        Assert.Equal(2, PlanTargets.MaxTargets(CraftAnalysis.Create(rune, Pool), target));
    }

    // Life comes from an essence too, but that would take the only crafted slot before the alloy.
    [Fact]
    public void PlanKeepsTheCraftedSlotForTheAlloy()
    {
        var pool = AmuletLab.Pool;
        var alloy = pool.Essence.Single(m => m.Name == "Sovereign Alloy");
        var lab = new AmuletLab(5);
        var target = new CraftTarget(AmuletLab.Ladders("to maximum Life").Append(alloy.LadderKey).ToHashSet());
        var magic = AmuletLab.Analyze(lab.MagicWhere(i => !AmuletLab.Has(i, "maximum Life"), mods: 1));

        var plan = GoalPlan.Build(magic, target, 2, TestData.Price);

        Assert.Null(plan.Stopped);
        Assert.Single(plan.Stages, s => s.Choice.Step.Spec?.Action == StepAction.Essence);
        Assert.Contains(plan.Stages, s => s.Choice.Step.Spec?.Essence == alloy);
    }
}
