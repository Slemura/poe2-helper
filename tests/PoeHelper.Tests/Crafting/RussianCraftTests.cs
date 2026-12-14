using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Crafting;

// The rare amulet copied in the Russian client, against poe2db's Russian and English amulet pages of the same day.
public class RussianCraftTests
{
    private static ModPool Pool(string file) =>
        Poe2DbModParser.Parse("Amulets", File.ReadAllText(TestData.PathOf("poe2db-ru", file)), DateTime.UnixEpoch);

    private static CraftItem Amulet() =>
        CraftItem.Parse(ClientText.ToEnglishLabels(File.ReadAllText(TestData.PathOf("items-ru", "rare_amulet.txt"))))!;

    [Fact]
    public void TheCopyReadsAsACraftItem()
    {
        var item = Amulet();

        Assert.Equal(("Amulets", "Rare", 79), (item.ItemClass, item.Rarity, item.ItemLevel));
        Assert.Equal("Amulets", ModPages.For(item)?.Id);
        Assert.Equal(6, item.Mods.Count);
        Assert.Equal(ModOrigin.Fractured, item.Mods[0].Origin);
        Assert.Equal((AffixKind.Prefix, "Графский", 1), (item.Mods[0].Kind, item.Mods[0].Name, item.Mods[0].Tier));
        Assert.Equal(ModOrigin.Desecrated, item.Mods[4].Origin);
    }

    [Fact]
    public void ModsGetTheirEnglishNamesAndLines()
    {
        var item = CraftTranslation.Translate(Amulet(), Pool("Amulets.json"), Pool("Amulets.us.json"));

        Assert.Equal(["Countess'", "Impregnable", "of the Sorcerer", "of Kurgal", "of the Titan"],
            item.Mods.Where(m => m.Origin != ModOrigin.Essence).Select(m => m.Name));
        Assert.Equal(["+50(47-50) to Spirit"], item.Mods[0].Lines);
        Assert.Equal(["+5(3-5)% to Quality of all Skills"], item.Mods[4].Lines);
    }

    [Fact]
    public void TheAnalysisFindsEveryMod()
    {
        var english = Pool("Amulets.us.json");
        var item = CraftTranslation.Translate(Amulet(), Pool("Amulets.json"), english);

        var analysis = CraftAnalysis.Create(item, english);

        Assert.All(analysis.Mods, m => Assert.NotNull(m.Match));
        Assert.Equal((3, 3), (analysis.Prefixes, analysis.Suffixes));
    }

    [Fact]
    public void TheTabShowsModsInRussian()
    {
        var (russian, english) = (Pool("Amulets.json"), Pool("Amulets.us.json"));
        var locale = new ModLocale(english, russian);
        var item = CraftTranslation.Translate(Amulet(), russian, english);

        Assert.True(locale.Count > english.Normal.Count);
        var spirit = english.Normal.First(m => m.Name == "Countess'");
        Assert.Equal(("Графский", "+(47–50) к духу"), (locale.Of(spirit).Name, locale.Of(spirit).Text));
        var shown = locale.Of(item.Mods[0]);
        Assert.Equal(("Графский", "+50(47-50) к духу"), (shown.Name, shown.Lines[0]));
    }

    [Fact]
    public void CurrencyAndStepNamesAreShownInRussian()
    {
        var names = new LocalNames("ru");
        names.AddItem("Сфера возвышения", "Exalted Orb");
        names.AddItem("Предзнаменование великого возвышения", "Omen of Greater Exaltation");
        names.AddItem("Сущность тела", "Essence of the Body");
        names.Freeze();
        GameNames.Names = names;
        try
        {
            Assert.Equal("Сфера возвышения + Предзнаменование великого возвышения", GameNames.Of("Exalted Orb + Greater Exaltation"));
            Assert.Equal("Сущность тела", ((Phrase)"Essence of the Body").Text());
            Assert.Equal("Chaos Orb", GameNames.Of("Chaos Orb"));
            Assert.Equal("Очернённые свойства", PhraseText.Section("desecrated", "Desecrated Modifiers"));
        }
        finally
        {
            GameNames.Names = null;
        }
    }
    [Fact]
    public void ABodyArmourIsReadWithItsDefencesAndDesecratedMods()
    {
        var english = ClientText.ToEnglishLabels(File.ReadAllText(TestData.PathOf("items-ru", "rare_body_armour.txt")));
        Assert.Contains("{ Implicit Modifier — Здоровье }", english);
        Assert.Contains("Sockets: S S S", english);
        var item = CraftItem.Parse(english)!;
        Assert.Equal("Body Armours", item.ItemClass);
        Assert.True(item.HasArmour && item.HasEvasion && !item.HasEnergyShield && item.Corrupted);
        Assert.Equal(82, item.ItemLevel);
        Assert.Equal(6, item.Mods.Count);
        Assert.All(item.Mods, m => Assert.Equal(ModOrigin.Desecrated, m.Origin));
        Assert.Equal(3, item.Mods.Count(m => m.Kind == AffixKind.Prefix));
        Assert.NotNull(ModPages.For(item));
    }
}
