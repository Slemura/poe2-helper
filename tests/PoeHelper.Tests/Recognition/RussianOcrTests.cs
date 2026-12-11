using PoeHelper.Tests.Support;

namespace PoeHelper.Tests.Recognition;

// Masks saved from a Russian client at 1440p. Without a margin the engine lost the second word.
// The bound is the error rate name lookup forgives.
public class RussianOcrTests
{
    [Theory]
    [InlineData("mirror.png", "Зеркало Каландры")]
    [InlineData("chance.png", "Сфера удачи")]
    [InlineData("divine.png", "Божественная сфера")]
    public async Task OneLineNamesAreReadWhole(string file, string expected)
    {
        // Machines without the Russian OCR pack (CI) have nothing to check.
        if (HeaderOcr.TryCreate("ru") is not { } ocr)
            return;
        var mask = await BgraImage.LoadAsync(TestData.PathOf("ocr-ru", file));

        var lines = await ocr.RecognizeAsync(mask, singleLine: true);

        var read = Assert.Single(lines);
        Assert.True(TextCompare.Cer(TextCompare.NameKey(expected), TextCompare.NameKey(read)) <= 0.2, $"read '{read}'");
    }
}
