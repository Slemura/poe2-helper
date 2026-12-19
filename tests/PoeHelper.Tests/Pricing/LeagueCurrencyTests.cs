using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Pricing;

public class LeagueCurrencyTests
{
    // Header texts as OCR read them in the game.
    [Theory]
    [InlineData("AURIC GOLD", "Auric Gold")]
    [InlineData("SOVEREIGN IRON", "Sovereign Iron")]
    [InlineData("SANGUINE IRON", "Sanguine Iron")]
    [InlineData("CRIMSON IRON", "Crimson Iron")]
    [InlineData("RAW BLOODSTONE", "Raw Bloodstone")]
    [InlineData("INCURABLE HIDE", "Incurable Hide")]
    [InlineData("SCARLET HIDE", "Scarlet Hide")]
    [InlineData("BLOODVIAL OF KOMAKI", "Bloodvial of Komaki")]
    [InlineData("BLOODVIAL OF RITHVA", "Bloodvial of Rithva")]
    [InlineData("BLOODVIAL OF SEVIRA", "Bloodvial of Sevira")]
    public void ForgemarksAndBloodmarksHaveAPrice(string header, string name)
    {
        var answer = new PriceQuery(TestData.Poe2Prices).Passive("Currency", [header]);

        Assert.Equal("Price", answer.Kind);
        Assert.Equal(name, answer.Name.Literal);
    }
}
