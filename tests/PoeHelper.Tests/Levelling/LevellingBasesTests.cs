using PoeHelper.Domain.Levelling;
using PoeHelper.Infrastructure.Levelling;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Levelling;

public sealed class LevellingBasesTests
{
    private static IReadOnlyList<BaseItem> Bases(string page) =>
        Poe2DbBases.Parse(File.ReadAllText(TestData.PathOf("poe2db", page + ".bases.html")));

    [Fact]
    public void ClassPageGivesBasesWithDropLevelsAndProperties()
    {
        var swords = Bases("One_Hand_Swords");

        Assert.Equal(1, swords.Single(b => b.Name == "Shortsword").Level);
        var broadsword = swords.Single(b => b.Name == "Broadsword");
        Assert.Equal(5, broadsword.Level);
        Assert.Contains("Physical Damage: 9-12", broadsword.Properties);
        Assert.Contains("Attacks per Second: 1.5", broadsword.Properties);
        Assert.Equal(16, swords.Single(b => b.Name == "Scimitar").Level);
        Assert.Single(swords, b => b.Name == "Golden Blade");
    }

    [Fact]
    public void RuneforgedBasesAreLeftOut()
    {
        var armours = Bases("Body_Armours_str");

        Assert.DoesNotContain(armours, b => b.Name.StartsWith("Runeforged ", StringComparison.Ordinal) || b.Name.StartsWith("Runemastered ", StringComparison.Ordinal));
        Assert.Equal(4, armours.Single(b => b.Name == "Fur Plate").Level);
        Assert.Contains(armours, b => b.Name == "Warlord Cuirass");
    }

    [Fact]
    public void CampaignZonesNameTheFirstZoneOfALevel()
    {
        var zones = CampaignZoneData.Load();

        Assert.Equal("The Grelwood", zones.FirstAt(4)!.Name);
        Assert.Equal(16, zones.FirstAt(16)!.Level);
        Assert.Equal(33, zones.FirstAt(32)!.Level); // no level 32 zone: Sandswept Marsh, level 33
        Assert.Null(zones.FirstAt(80));
        Assert.DoesNotContain(zones.All, z => z.Code.StartsWith("C_", StringComparison.Ordinal));
        Assert.All(zones.All, z => Assert.Equal(z.Name.Trim(), z.Name));
    }

    [Fact]
    public void BasesAroundAnAreaLevelAndOnesThatStartOnTheWay()
    {
        var swords = Bases("One_Hand_Swords");

        var (current, next) = LevellingBases.Around(swords, 15);
        Assert.Equal("Sanctuary Sword", current!.Name);
        Assert.Equal("Scimitar", next!.Name);

        Assert.Equal(["Scimitar"], LevellingBases.StartingBetween(swords, 15, 17).Select(b => b.Name));
        Assert.Empty(LevellingBases.StartingBetween(swords, 17, 17));
    }

    [Fact]
    public void OnlyANewHighestAreaLevelAnnouncesBases()
    {
        var progress = new LevellingProgress();

        Assert.Null(progress.Enter(12, initial: true)); // the zone the program starts in: remembered only
        Assert.Equal(12, progress.Enter(14, initial: false));
        Assert.Null(progress.Enter(13, initial: false)); // back to an older zone
        Assert.Null(progress.Enter(14, initial: false));
        Assert.Equal(14, progress.Enter(16, initial: false));
        Assert.Equal(16, progress.Highest);

        var fresh = new LevellingProgress();
        Assert.Null(fresh.Enter(5, initial: false)); // nothing known before: no "from" level
        Assert.Equal(5, fresh.Highest);
    }
}
