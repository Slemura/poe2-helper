using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Recognition;

// Header panels of lineage support gems cut from 4K screenshots and put into an empty frame.
public class GemHeaderTests
{
    private const int Left = 1900, Top = 300;

    [Theory]
    [InlineData("tacatis-ire.png", "Tacati's Ire", 2160)]
    [InlineData("tacatis-ire.png", "Tacati's Ire", 1440)]
    [InlineData("tacatis-ire.png", "Tacati's Ire", 1080)]
    [InlineData("uhtreds-augury.png", "Uhtred's Augury", 2160)]
    [InlineData("uhtreds-augury.png", "Uhtred's Augury", 1440)]
    [InlineData("uhtreds-augury.png", "Uhtred's Augury", 1080)]
    public async Task LineageGemIsPricedOnHover(string file, string name, int frameHeight)
    {
        var frame = await Frame(file, frameHeight);
        var scale = frameHeight / 2160.0;

        var found = Assert.Single(GemHeaderFinder.Find(frame, scale));
        Assert.InRange(found.Header.Left / scale, Left, Left + 20);
        Assert.InRange(found.Header.Top / scale, Top - 5, Top + 15);

        // Machines without the English OCR pack stop here.
        if (HeaderOcr.TryCreate("en-US") is not { } ocr)
            return;
        var header = await new TooltipReader(ocr).ReadAsync(frame, frame.Width / 2, frame.Height / 2, new ReadTimings());

        Assert.Equal("Gem", header?.Rarity);
        var answer = new PriceQuery(TestData.Poe2Prices).Passive(header!.Rarity, header.Lines);
        Assert.Equal("Price", answer.Kind);
        Assert.Equal(name, answer.Name.Literal);
    }

    [Fact]
    public void OrdinaryGemHasNoPriceByName() =>
        Assert.Equal("NoPrice", new PriceQuery(TestData.Poe2Prices).Passive("Gem", ["FROSTFIRE"]).Kind);

    private static async Task<BgraImage> Frame(string file, int height)
    {
        const int width4K = 3840, height4K = 2160;
        var panel = await BgraImage.LoadAsync(TestData.PathOf("gem-headers", file));
        var pixels = new byte[width4K * height4K * 4];
        for (var y = 0; y < panel.Height; y++)
            Array.Copy(panel.Pixels, y * panel.Width * 4, pixels, ((Top + y) * width4K + Left) * 4, panel.Width * 4);
        return new BgraImage(width4K, height4K, pixels).Resize(width4K * height / height4K, height);
    }
}
