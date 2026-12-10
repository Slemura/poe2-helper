using PoeHelper.Application.Farming;
using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Farming;

// Waystones and tablets copied from the Russian client (2026-12) against poe2db's pages of the same day in both languages.
public class RussianFarmTests
{
    private static string Tables(FarmItemKind kind, string suffix) =>
        File.ReadAllText(TestData.PathOf("poe2db-ru", Poe2DbFarmMods.PageOf(kind) + suffix));

    private static FarmModPool Pool(FarmItemKind kind) => Poe2DbFarmMods.Parse(kind, Tables(kind, ".farm.us.html"), DateTime.UnixEpoch);

    private static FarmLocale Locale(FarmItemKind kind) =>
        new(Poe2DbFarmMods.PairLines(Tables(kind, ".farm.us.html"), Tables(kind, ".farm.html")));

    private static string Item(string file) => File.ReadAllText(TestData.PathOf("items-ru", file));

    private static FarmVerdict Check(string file, FarmItemKind kind, params FarmPart[] parts)
    {
        var text = Item(file);
        var locale = Locale(kind);
        var verdict = FarmVerdict.Check(FarmClientText.ToEnglish(text, locale), new FarmPreset { Name = "t", Parts = [.. parts] },
            k => k == kind ? Pool(kind) : null)!;
        return FarmClientText.Localize(verdict, text, locale);
    }

    [Fact]
    public void EveryWaystoneAndTabletRowIsPaired()
    {
        // Distinct templates: tiers of a mod share one.
        Assert.InRange(Locale(FarmItemKind.Waystone).Count, 60, 200);
        Assert.InRange(Locale(FarmItemKind.Tablet).Count, 40, 200);
    }

    [Fact]
    public void TheWaystoneIsReadWithItsTierPropertiesAndMods()
    {
        var english = FarmClientText.ToEnglish(Item("rare_waystone.txt"), Locale(FarmItemKind.Waystone));
        Assert.Contains("Waystone (Tier 15)", english);
        Assert.Equal(7, FarmMods.Properties(english)[FarmRewardKind.PackSize]);
        Assert.Equal(45, FarmMods.Properties(english)[FarmRewardKind.WaystoneChance]);

        var verdict = Check("rare_waystone.txt", FarmItemKind.Waystone);
        Assert.Equal(15, verdict.Tier);
        Assert.Equal(4, verdict.Mods.Count);
        Assert.All(verdict.Mods, m => Assert.NotNull(m.Mod));
        // Shown as the game shows them, without tier ranges.
        Assert.Equal("Путевой камень (Ур. 15)", verdict.BaseType);
        Assert.Equal("Меткость монстров повышена на 40%", verdict.Mods[0].Text);
    }

    [Fact]
    public void TheTabletIsReadWithItsTypeAndMods()
    {
        var verdict = Check("rare_tablet.txt", FarmItemKind.Tablet);
        Assert.Equal(TabletType.Irradiated, verdict.Tablet);
        Assert.Equal(4, verdict.Mods.Count);
        Assert.All(verdict.Mods, m => Assert.NotNull(m.Mod));
        Assert.Equal("Заражённая плитка", verdict.BaseType);
    }

    [Fact]
    public void ProblemsNameTheWaystonePropertiesAndModsInRussian()
    {
        var waystone = Check("rare_waystone.txt", FarmItemKind.Waystone);
        var mod = waystone.Mods[2].Mod!;
        var verdict = Check("rare_waystone.txt", FarmItemKind.Waystone, new FarmPart
        {
            Item = FarmItemKind.Waystone,
            Thresholds = { [FarmRewardKind.PackSize] = 8 },
            Rules = [new FarmRule(mod.Key, FarmRuleMode.Want, 33)],
        });
        var problems = string.Join("; ", verdict.Best!.Problems.Select(p => p.Text()));
        Assert.Contains("Размер групп монстров", problems);
        Assert.Contains("к сопротивлению монстров стихиям", problems);
        Assert.DoesNotContain("Pack Size", problems);
        Assert.True(ClientText.IsRussian(Item("rare_tablet.txt")));
    }
    [Fact]
    public void TheFarmTabShowsModsInRussianWithEnglishKeys()
    {
        var pool = Pool(FarmItemKind.Tablet);
        var mod = pool.Mods.First(m => m.Key == "Map has #% increased chance to contain Strongboxes");
        var shown = Locale(FarmItemKind.Tablet).Localize(mod);
        Assert.Equal(mod.Key, shown.Key);
        Assert.Equal("На карте с увеличенным на (70–100)% шансом можно встретить ларцы", shown.Tiers[^1].Lines[0].Replace('—', '–'));
        // Every mod gets Russian lines.
        Assert.All(pool.Mods.Select(Locale(FarmItemKind.Tablet).Localize), m => Assert.Matches("[а-я]", m.Text));
        Assert.All(Pool(FarmItemKind.Waystone).Mods.Select(Locale(FarmItemKind.Waystone).Localize), m => Assert.Matches("[а-я]", m.Text));
    }
}
