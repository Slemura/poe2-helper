using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

public class ModMatchTests
{
    // Every lord mod of one lord and kind has the same name ("of Kurgal" T1): the text decides which one it is.
    [Fact]
    public void ModsSharingANameAreToldApartByText()
    {
        var pool = AmuletLab.Pool;
        foreach (var mod in pool.Normal.Concat(pool.Desecrated).Concat(pool.Essence).Where(m => m.Name != null))
        {
            var rolled = CraftSim.Rolled(mod, ModOrigin.Desecrated, new Random(1));
            Assert.Equal(mod.LadderKey, pool.Find(mod.Name, mod.Kind, mod.Tier, rolled.Lines)?.LadderKey);
        }
    }
}
