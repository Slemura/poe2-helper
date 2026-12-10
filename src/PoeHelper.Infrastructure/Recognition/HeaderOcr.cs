using Windows.Globalization;
using Windows.Media.Ocr;

namespace PoeHelper.Infrastructure.Recognition;

public enum Preprocess
{
    Raw,
    GrayInverted,
    ColorMask,
}

public sealed class HeaderOcr
{
    private readonly OcrEngine _engine;
    private readonly int _pad;

    private HeaderOcr(OcrEngine engine, int pad) => (_engine, _pad) = (engine, pad);

    // The Russian engine drops words when the letters nearly touch the crop edges ("Сфера удачи" read as nothing,
    // "Зеркало Каландры" as "Зеркио"); a white margin fixes it. English keeps the crop it was tuned on.
    public const int RussianPad = 20;

    public static HeaderOcr? TryCreate(string language) =>
        OcrEngine.TryCreateFromLanguage(new Language(language)) is { } engine
            ? new HeaderOcr(engine, language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? 0 : RussianPad)
            : null;

    public static IEnumerable<string> AvailableLanguages() =>
        OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag);

    // Below 60 ornaments get into the area and the filter rejects real headers; 70 cuts long names (fitted on the PoE 1 corpus).
    public static int MarginX4K { get; set; } = 60;

    public static ScreenRect TextArea(HeaderCandidate header, double scale)
    {
        var marginX = (int)(MarginX4K * scale);
        var marginY = (int)(8 * scale);
        var r = header.ScreenRect;
        return ScreenRect.FromEdges(r.Left + marginX, r.Top + marginY, r.Right - marginX, r.Bottom - marginY);
    }

    // At lower resolutions header letters are tiny (~15 px at 1080p) and Windows OCR misses them:
    // upscale to the size the mask was tuned on.
    public static BgraImage ToBaseScale(BgraImage crop, double scale) =>
        scale >= 0.95 || crop.Width == 0 || crop.Height == 0
            ? crop
            : crop.Resize((int)Math.Round(crop.Width / scale), (int)Math.Round(crop.Height / scale));

    // singleLine: the banner holds one line of text, but OCR may split it (Russian OCR breaks long words off a line):
    // all words, left to right, make one line.
    public async Task<string[]> RecognizeAsync(BgraImage crop, bool singleLine = false)
    {
        using var bitmap = (_pad > 0 ? Pad(crop, _pad) : crop).ToSoftwareBitmap();
        var result = await _engine.RecognizeAsync(bitmap);
        if (singleLine && result.Lines.Count > 1)
            return [string.Join(" ", result.Lines.SelectMany(l => l.Words).OrderBy(w => w.BoundingRect.X).Select(w => w.Text))];
        return result.Lines.Select(l => l.Text).ToArray();
    }

    // A white margin around a mask (black text on white).
    public static BgraImage Pad(BgraImage mask, int px)
    {
        var width = mask.Width + 2 * px;
        var pixels = new byte[width * (mask.Height + 2 * px) * 4];
        Array.Fill(pixels, (byte)255);
        for (var y = 0; y < mask.Height; y++)
            Array.Copy(mask.Pixels, y * mask.Width * 4, pixels, ((y + px) * width + px) * 4, mask.Width * 4);
        return new BgraImage(width, mask.Height + 2 * px, pixels);
    }

    public static BgraImage Prepare(BgraImage crop, Preprocess mode) => mode switch
    {
        Preprocess.GrayInverted => GrayInverted(crop),
        Preprocess.ColorMask => ColorMask(crop),
        _ => crop,
    };

    private static BgraImage GrayInverted(BgraImage crop)
    {
        var lum = crop.Luminance();
        int min = 255, max = 0;
        foreach (var l in lum)
        {
            min = Math.Min(min, l);
            max = Math.Max(max, l);
        }
        var range = Math.Max(1, max - min);
        var pixels = new byte[crop.Pixels.Length];
        for (var i = 0; i < lum.Length; i++)
        {
            var v = (byte)(255 - (lum[i] - min) * 255 / range);
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = v;
            pixels[i * 4 + 3] = 255;
        }
        return new BgraImage(crop.Width, crop.Height, pixels);
    }

    private static BgraImage ColorMask(BgraImage crop)
    {
        var (tb, tg, tr) = TextColor(crop);
        var p = crop.Pixels;
        var pixels = new byte[p.Length];
        const int threshold = 70;
        for (var i = 0; i < p.Length; i += 4)
        {
            var db = p[i] - tb;
            var dg = p[i + 1] - tg;
            var dr = p[i + 2] - tr;
            var near = db * db + dg * dg + dr * dr < threshold * threshold;
            var v = near ? (byte)0 : (byte)255;
            pixels[i] = pixels[i + 1] = pixels[i + 2] = v;
            pixels[i + 3] = 255;
        }
        return new BgraImage(crop.Width, crop.Height, pixels);
    }

    // Median per channel over the brightest 3% of banner pixels.
    public static (int B, int G, int R) TextColor(BgraImage crop)
    {
        var lum = crop.Luminance();
        var order = Enumerable.Range(0, lum.Length).OrderByDescending(i => lum[i]).Take(Math.Max(1, lum.Length * 3 / 100)).ToArray();
        int Median(int channel) => order.Select(i => crop.Pixels[i * 4 + channel]).OrderBy(v => v).ElementAt(order.Length / 2);
        return (Median(0), Median(1), Median(2));
    }
}
