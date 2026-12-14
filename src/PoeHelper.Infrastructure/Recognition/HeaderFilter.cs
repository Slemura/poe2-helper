namespace PoeHelper.Infrastructure.Recognition;

// Thresholds fitted on the PoE 1 corpus: all 41 real headers have no vertical lines, text offset from centre <= 0.033,
// colour uniformity >= 0.59, width >= 573 px (4K).
public static class HeaderFilter
{
    // Header text colours measured on the corpus. Rare PoE 2 items also come in a dimmer variant (~200,176,79).
    public static readonly (string Rarity, int R, int G, int B)[] Palette =
    [
        ("Rare", 254, 254, 118),
        ("Unique", 175, 95, 28),
        ("Magic", 135, 135, 254),
        ("Currency", 170, 158, 129),
        ("Gem", 13, 162, 155),
        ("Normal", 200, 200, 200),
        // PoE 2
        ("Rare", 238, 210, 79),
        ("Rare", 202, 177, 79),
        ("Unique", 225, 98, 20),
        ("Magic", 114, 141, 238),
        ("Currency", 160, 148, 121),
        ("Normal", 187, 187, 187),
    ];

    public const double MaxPaletteDistance = 50;

    public static bool Accept(HeaderCandidate candidate, HeaderFeatures f, double scale)
    {
        var height = candidate.ScreenRect.Height / scale;
        // Banner height at 4K: one line 59-71, two lines 107-115. Lower resolutions round to whole pixels: allow one frame pixel.
        var tolerance = 1 / scale;
        var heightOk = height >= 55 - tolerance && height <= 75 + tolerance || height >= 101 - tolerance && height <= 120 + tolerance;
        // At 1440p/1080p uniformity is measured by hue (real headers are >= 0.70 at all resolutions).
        return heightOk
               && candidate.ScreenRect.Width >= 450 * scale
               && f.VerticalLines == 0
               && f.CentroidOffset <= 0.05
               && (f.ColorConsistency >= 0.55 || f.HueConsistency >= 0.65)
               && f.BrightFraction is >= 0.02 and <= 0.25
               && Classify(f).Distance <= MaxPaletteDistance;
    }

    // A one-line banner is 59-71 px high at 4K, a two-line one 107-115.
    public static bool IsSingleLine(HeaderCandidate candidate, double scale) => candidate.ScreenRect.Height / scale < 88;

    public static (string Rarity, double Distance) Classify(HeaderFeatures f)
    {
        var byText = Classify(f.TextColor);
        if (f.BrightColor == default)
            return byText;
        var byBright = Classify(f.BrightColor);
        return byBright.Distance < byText.Distance ? byBright : byText;
    }

    public static (string Rarity, double Distance) Classify((int R, int G, int B) color) =>
        Palette
            .Select(p => (p.Rarity, Distance: Math.Sqrt(Sq(color.R - p.R) + Sq(color.G - p.G) + Sq(color.B - p.B))))
            .MinBy(p => p.Distance);

    private static double Sq(double v) => v * v;
}
