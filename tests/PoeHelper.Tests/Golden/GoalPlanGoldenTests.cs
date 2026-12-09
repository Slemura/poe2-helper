using System.Text;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Golden;

public class GoalPlanGoldenTests
{
    private static readonly AmuletLab Lab = new(5);
    private static readonly CraftItem Rare = Lab.RareOfTwoExalts(i => i.Mods.Count == 4 && AmuletLab.Reached(i, ThreeTargets) == 0);
    private static readonly CraftItem LoneSpirit = MakeLone();

    private static CraftTarget ThreeTargets => AmuletLab.Target("to Spirit", "to maximum Life", "to Fire Resistance");

    private static CraftTarget SpellAndSpirit => AmuletLab.Target("to Level of all Spell Skills", "to Spirit");

    // The player's amulet craft: Spirit fixed by Fracturing first, then Spell Skills, Armour, Perfect Essence of Enhancement
    // and Kurgal's Quality (a lord mod, so no other target may take the desecration slot).
    internal static CraftTarget FractureSpiritFive
    {
        get
        {
            var pool = AmuletLab.Pool;
            var spirit = AmuletLab.Ladders("to Spirit");
            var armour = pool.Normal.Where(m => m.Text.EndsWith("% increased Armour", StringComparison.Ordinal)).Select(m => m.LadderKey).ToHashSet();
            var spell = AmuletLab.Ladders("Level of all Spell Skills");
            var essence = pool.Essence.First(m => m.Name == "Perfect Essence of Enhancement").LadderKey;
            var quality = pool.Desecrated.Where(m => m.Text.Contains("Quality of all Skills", StringComparison.Ordinal)).Select(m => m.LadderKey);
            var t1 = spirit.Concat(armour).Concat(spell).ToDictionary(k => k, _ => 1);
            return new CraftTarget(spirit.Concat(armour).Concat(spell).Append(essence).Concat(quality).ToHashSet(), MaxTier: t1,
                Fracture: spirit.Single());
        }
    }

    public static TheoryData<string> Scenarios => new() { "white", "rare", "white-spell-spirit", "lone-spirit", "white-life-value", "white-fracture-spirit-five" };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public Task Plan(string scenario)
    {
        var (item, target) = scenario switch
        {
            "white" => (Lab.White, ThreeTargets),
            "rare" => (Rare, ThreeTargets),
            "white-spell-spirit" => (Lab.White, SpellAndSpirit),
            "lone-spirit" => (LoneSpirit, SpellAndSpirit),
            "white-life-value" => (Lab.White, NextStepGoldenTests.TargetFor("life-min-value")),
            "white-fracture-spirit-five" => (Lab.White, FractureSpiritFive),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        var analysis = AmuletLab.Analyze(item);
        var max = PlanTargets.MaxTargets(analysis, target);
        var text = new StringBuilder();
        text.AppendLine($"item {Describe.Item(item)}; max targets {max}");
        foreach (var fracture in new bool?[] { null, false, true })
        {
            text.AppendLine($"## fracture {fracture?.ToString() ?? "auto"}");
            text.Append(Describe.Plan(GoalPlan.Build(analysis, target, max, TestData.Price, fracture: fracture)));
        }
        return Verify(text.ToString()).UseParameters(scenario);
    }

    private static CraftItem MakeLone()
    {
        var magic = Lab.MagicWhere(i => AmuletLab.Has(i, "to Spirit"), mods: 1);
        var rare = Lab.Apply(magic, new StepSpec(StepAction.Add, Rarity: "Rare"));
        return rare with { Mods = rare.Mods.Where(m => m.Lines.Any(l => l.Contains("to Spirit", StringComparison.Ordinal))).ToList() };
    }
}
