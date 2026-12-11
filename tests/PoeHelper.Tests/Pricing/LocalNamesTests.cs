using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Pricing;

public class LocalNamesTests
{
    private const string StaticEn = """
        {"result":[{"id":"Currency","label":"Currency","entries":[
          {"id":"chaos","text":"Chaos Orb"},{"id":"alch","text":"Orb of Alchemy"},{"id":"exalted","text":"Exalted Orb"},
          {"id":"cat-x","text":"Refined Catalyst X"},{"id":"cat-y","text":"Refined Catalyst Y"}]}]}
        """;

    private const string StaticRu = """
        {"result":[{"id":"Currency","label":"Валюта","entries":[
          {"id":"alch","text":"Сфера алхимии"},{"id":"chaos","text":"Сфера хаоса"},{"id":"exalted","text":"Сфера возвышения"},
          {"id":"cat-x","text":"Очищенный катализатор Иш"},{"id":"cat-y","text":"Очищенный катализатор Тул"}]}]}
        """;

    // accessory: the uniques match; armour: the Russian list has an extra unique, so its uniques are skipped.
    private const string ItemsEn = """
        {"result":[
          {"id":"accessory","entries":[{"type":"Utility Belt"},
            {"type":"Unset Ring","name":"Bursting Decay","flags":{"unique":true}},
            {"type":"Utility Belt","name":"Mageblood","flags":{"unique":true}}]},
          {"id":"armour","entries":[{"type":"Grand Cuisses","name":"Ab Aeterno","flags":{"unique":true}}]},
          {"id":"gem","entries":[{"type":"Ancestral Cry"}]}]}
        """;

    private const string ItemsRu = """
        {"result":[
          {"id":"accessory","entries":[{"type":"Практичный ремень"},
            {"type":"Кольцо без камня","name":"Взрывное разложение","flags":{"unique":true}},
            {"type":"Практичный ремень","name":"Волшебная кровь","flags":{"unique":true}}]},
          {"id":"armour","entries":[{"type":"Колчан","name":"Лишний","flags":{"unique":true}},
            {"type":"Великолепные набедренники","name":"Извечные","flags":{"unique":true}}]},
          {"id":"gem","entries":[{"type":"Клич предков"}]}]}
        """;

    private static LocalNames Names() => TradeNames.Parse("ru", StaticEn, StaticRu, ItemsEn, ItemsRu);

    [Fact]
    public void ExchangeItemsMatchById()
    {
        var names = Names();

        Assert.Equal(("Сфера хаоса", "Chaos Orb"), names.Item("Сфера хаоса"));
        Assert.Equal(("Сфера алхимии", "Orb of Alchemy"), names.Item("СФЕРА АЛХИМИИ"));
    }

    [Fact]
    public void UniquesMatchByPositionOnlyWhereTheListsAgree()
    {
        var names = Names();

        Assert.Equal("Mageblood", names.Unique("Волшебная кровь")?.English);
        Assert.Equal("Utility Belt", names.Base("Практичный ремень")?.English);
        Assert.Null(names.Unique("Извечные"));
        Assert.Equal("Ancestral Cry", names.Item("Клич предков")?.English);
    }

    [Fact]
    public void OcrErrorsAndYoAreForgiven()
    {
        var names = Names();

        Assert.Equal("Exalted Orb", names.Item("Сфера возвышения")?.English);
        Assert.Equal("Exalted Orb", names.Item("Сфера возвьшения")?.English);
        Assert.Equal(TextCompare.Normalize("ЕЛКА"), TextCompare.Normalize("Ёлка"));
    }

    [Fact]
    public void RussianHeadersArePricedAndShownInRussian()
    {
        var russian = new PriceQuery(TestData.Poe2Prices, Names());
        var english = new PriceQuery(TestData.Poe2Prices);

        var chaos = russian.Passive("Currency", ["Сфера хаоса"]);
        Assert.Equal(english.Passive("Currency", ["Chaos Orb"]).Value, chaos.Value);
        Assert.Equal("Сфера хаоса", chaos.Name.Literal);

        var mageblood = russian.Passive("Unique", ["Волшебная кровь", "Практичный ремень"]);
        Assert.Equal(english.Passive("Unique", ["Mageblood", "Utility Belt"]).Value, mageblood.Value);
        Assert.Equal("Волшебная кровь", mageblood.Name.Literal);
    }

    [Fact]
    public void ANameSplitByOcrIsJoined()
    {
        var query = new PriceQuery(TestData.Poe2Prices, Names());

        var chaos = query.Passive("Currency", ["Сфера", "хаоса"]);

        Assert.Equal("Сфера хаоса", chaos.Name.Literal);
        Assert.NotNull(chaos.Value);
    }

    [Fact]
    public void ATextNearlyAsCloseToTwoNamesIsNotGuessed()
    {
        var names = Names();

        Assert.Null(names.Item("Очищенный катализатор"));
        Assert.Equal("Refined Catalyst Y", names.Item("Очищенный катализатор Тул")?.English);
    }

    [Fact]
    public void LookalikeLettersOfTheOtherScriptMatch()
    {
        var query = new PriceQuery(TestData.Poe2Prices, Names());

        var chance = query.Passive("Currency", ["0RB ор CHANCE"]);

        Assert.Equal("Orb of Chance", chance.Name.Literal);
        Assert.NotNull(chance.Value);
        Assert.Equal("Exalted Orb", Names().Item("Сфeра возвышения")?.English);
    }

    [Fact]
    public void NinjaNamesGetTheirLocalNames()
    {
        var names = Names();

        Assert.Equal("Сфера хаоса", names.LocalItem("Chaos Orb"));
        Assert.Equal("Волшебная кровь", names.LocalUnique("Mageblood"));
        Assert.Equal("Практичный ремень", names.LocalBase("Utility Belt"));
        Assert.Null(names.LocalItem("Mirror of Kalandra"));
    }

    [Fact]
    public void UnknownRussianTextIsNotFound()
    {
        var query = new PriceQuery(TestData.Poe2Prices, Names());

        Assert.Equal("NotFound", query.Passive("Currency", ["Совсем другой предмет"]).Kind);
        Assert.Equal("NoPrice", query.Passive("Rare", ["Гибельный круг", "Кольцо без камня"]).Kind);
    }
}
