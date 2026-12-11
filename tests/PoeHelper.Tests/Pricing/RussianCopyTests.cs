using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Pricing;

// Ctrl+Alt+C in the Russian client; the fixtures are items copied in the game.
public class RussianCopyTests
{
    private static string Copy(string name) => File.ReadAllText(TestData.PathOf("items-ru", name));

    private static ClipboardItem Parse(string name) => ClipboardItem.Parse(ClientText.ToEnglishLabels(Copy(name)));

    private static PriceQuery Query()
    {
        var names = new LocalNames("ru");
        names.AddItem("Совершенная сфера хаоса", "Perfect Chaos Orb");
        names.AddUnique("Андвариус", "Andvarius");
        names.AddBase("Золотое кольцо", "Gold Ring");
        names.Freeze();
        return new PriceQuery(TestData.Poe2Prices, names);
    }

    [Fact]
    public void LabelsAndRaritiesAreRead()
    {
        var chaos = Parse("perfect_chaos.txt");
        var ring = Parse("andvarius.txt");
        var amulet = Parse("rare_amulet.txt");

        Assert.True(ClipboardPriceCheck.IsItemText(ClientText.ToEnglishLabels(Copy("andvarius.txt"))));
        Assert.Equal(("Currency", 75), (chaos.Rarity, chaos.StackSize));
        Assert.Equal(["Совершенная сфера хаоса"], chaos.Header);
        Assert.Equal(("Unique", true), (ring.Rarity, ring.Corrupted));
        Assert.Equal(["Андвариус", "Золотое кольцо"], ring.Header);
        Assert.Equal("Rare", amulet.Rarity);
    }

    [Fact]
    public void AStackIsPricedWithItsRussianName()
    {
        var item = Parse("perfect_chaos.txt");

        var answer = Query().Active(item);

        var english = new PriceQuery(TestData.Poe2Prices).Active(item with { Header = ["Perfect Chaos Orb"] });
        Assert.Equal(english.Value, answer.Value);
        Assert.Equal("Совершенная сфера хаоса ×75", answer.Name.Literal);
    }

    [Fact]
    public void AUniqueIsPricedWithItsRussianName()
    {
        var item = Parse("andvarius.txt");

        var answer = Query().Active(item);

        var english = new PriceQuery(TestData.Poe2Prices).Active(item with { Header = ["Andvarius", "Gold Ring"] });
        Assert.NotNull(answer.Value);
        Assert.Equal(english.Value, answer.Value);
        Assert.Equal("Андвариус", answer.Name.Literal);
    }

    [Fact]
    public void ARareIsNotPriced() => Assert.Equal("NoPrice", Query().Active(Parse("rare_amulet.txt")).Kind);

    [Fact]
    public void EnglishTextIsLeftAsItIs()
    {
        const string text = "Item Class: Stackable Currency\nRarity: Currency\nChaos Orb";

        Assert.Same(text, ClientText.ToEnglishLabels(text));
    }
}
