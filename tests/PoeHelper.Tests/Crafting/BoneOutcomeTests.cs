using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

// The staff from a player report: T1 Extra Fire prefix, T8 Intelligence suffix; targets T1 Spell and T1 Fire Damage.
// Ancient Jawbone drops mods below level 40, so it offers T1 more often than Preserved: the outcome line shows the T1
// chance after the reveal, not the share of the whole ladder (which made Preserved look better).
public class BoneOutcomeTests
{
    private static readonly ModPool Pool = TestData.ModPool("Staves");

    private static string Ladder(string text) => Pool.Normal.First(m => m.Kind == AffixKind.Prefix && m.Text.EndsWith(text, StringComparison.Ordinal)).LadderKey;

    private static CraftMod Mod(Func<AffixMod, bool> pick)
    {
        var m = Pool.Normal.Where(pick).MinBy(x => x.Tier)!;
        return new CraftMod(m.Kind, ModOrigin.Normal, m.Name, m.Tier, [], [m.Text]);
    }

    [Fact]
    public void AncientOffersT1MoreOftenThanPreserved()
    {
        var page = ModPages.All.First(p => p.Id == "Staves");
        var item = BlankItems.For(page, 82) with
        {
            Rarity = "Rare",
            Mods = [Mod(m => m.LadderKey.Contains("|FireDamage|", StringComparison.Ordinal)), Mod(m => m.Kind == AffixKind.Suffix && m.Text.EndsWith("to Intelligence", StringComparison.Ordinal))],
        };
        var spell = Ladder("% increased Spell Damage");
        var fire = Ladder("% increased Fire Damage");
        var target = new CraftTarget(new HashSet<string> { spell, fire }) with { MaxTier = new Dictionary<string, int> { [spell] = 1, [fire] = 1 } };
        var steps = NextStep.Evaluate(CraftAnalysis.Create(item, Pool), target);
        StepResult Step(string bone) => steps.First(r => r.Label == $"{bone} Jawbone + Sinistral Necromancy + Abyssal Echoes");
        static double Spell(StepResult r) => r.Outcomes.First(o => o.Text.EndsWith("increased Spell Damage", StringComparison.Ordinal)).Chance;

        Assert.True(Step("Ancient").Good > Step("Preserved").Good);
        Assert.True(Spell(Step("Ancient")) > Spell(Step("Preserved")));
        Assert.True(Spell(Step("Ancient")) <= Step("Ancient").Good + 1e-9);
    }
}
