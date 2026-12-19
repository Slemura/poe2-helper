namespace PoeHelper.Infrastructure.Recognition;

// Header: the top panel across the tooltip. Name: only the text of the name.
public sealed record GemHeader(ScreenRect Header, ScreenRect Name);

// PoE 2 gems have no centred banner: the name is at the left in its own teal, with the gem type right under it
// from the same left edge. Sizes are for 4K, measured on lineage support gems, and scale with frame height.
public static class GemHeaderFinder
{
    private static readonly (int R, int G, int B) NameColor = (108, 188, 178);
    private static readonly (int R, int G, int B) TypeColor = (103, 144, 141);

    // Letters are filled with one flat colour, also after scaling to 1080p, while scenery only comes near it:
    // the share of almost exact pixels tells them apart (names >= 0.12, types >= 0.10 at 1080p).
    private const int ExactTolerance = 20;
    private const int EdgeTolerance = 30;
    private const double MinNameFraction = 0.08;
    private const double MinTypeFraction = 0.06;

    private const int RowStep4K = 8;
    private const int MaxWordGap4K = 40;
    private const int MinNameWidth4K = 60;
    // Capitals are 28 px; accents and commas add to it.
    private const int MinNameHeight4K = 22;
    private const int MaxNameHeight4K = 44;

    private const int TypeTop4K = 14;
    private const int TypeBottom4K = 46;
    private const int TypeWidth4K = 60;

    private const int NameLeft4K = 54;
    private const int NameBottom4K = 48;
    private const int HeaderWidth4K = 1350;
    private const int HeaderHeight4K = 110;

    public static List<GemHeader> Find(BgraImage image, double scale)
    {
        int Px(double size) => (int)Math.Round(size * scale);
        var found = new List<GemHeader>();
        for (var y = 0; y < image.Height; y += Math.Max(3, Px(RowStep4K)))
            foreach (var (x0, x1) in NameRuns(image, y, Px(MaxWordGap4K), Px(MinNameWidth4K)))
            {
                if (found.Any(f => y >= f.Name.Top && y < f.Name.Bottom && x0 < f.Name.Right && x1 > f.Name.Left))
                    continue;
                var name = NameBounds(image, y, x0, x1, Px(MaxWordGap4K), Px(MaxNameHeight4K));
                if (name.Height < Px(MinNameHeight4K) || name.Height > Px(MaxNameHeight4K) ||
                    Fraction(image, name, NameColor) < MinNameFraction || Fraction(image, TypeArea(name, Px), TypeColor) < MinTypeFraction)
                    continue;
                var top = name.Bottom - Px(NameBottom4K);
                var header = new ScreenRect(name.Left - Px(NameLeft4K), top, Px(HeaderWidth4K), Px(HeaderHeight4K));
                found.Add(new GemHeader(header.Intersect(new ScreenRect(0, 0, image.Width, image.Height)), name));
            }
        return found;
    }

    private static IEnumerable<(int X0, int X1)> NameRuns(BgraImage image, int y, int maxGap, int minWidth)
    {
        int start = -1, last = -1;
        for (var x = 0; x < image.Width; x++)
        {
            if (!IsNear(image, x, y, NameColor, ExactTolerance))
                continue;
            if (start >= 0 && x - last > maxGap)
            {
                if (last - start >= minWidth)
                    yield return (start, last + 1);
                start = -1;
            }
            if (start < 0)
                start = x;
            last = x;
        }
        if (start >= 0 && last - start >= minWidth)
            yield return (start, last + 1);
    }

    private static ScreenRect NameBounds(BgraImage image, int y, int x0, int x1, int maxGap, int maxHeight)
    {
        bool Row(int row) => Enumerable.Range(x0, x1 - x0).Any(x => IsNear(image, x, row, NameColor, EdgeTolerance));
        int top = y, bottom = y + 1;
        while (top > 0 && bottom - top <= maxHeight && Row(top - 1))
            top--;
        while (bottom < image.Height && bottom - top <= maxHeight && Row(bottom))
            bottom++;

        bool Column(int x) => Enumerable.Range(top, bottom - top).Any(row => IsNear(image, x, row, NameColor, EdgeTolerance));
        for (var x = x0 - 1; x >= Math.Max(0, x0 - maxGap); x--)
            if (Column(x))
                x0 = x;
        for (var x = x1; x < Math.Min(image.Width, x1 + maxGap); x++)
            if (Column(x))
                x1 = x + 1;
        return ScreenRect.FromEdges(x0, top, x1, bottom);
    }

    private static ScreenRect TypeArea(ScreenRect name, Func<double, int> px) => ScreenRect.FromEdges(
        name.Left, name.Bottom + px(TypeTop4K), name.Left + px(TypeWidth4K), name.Bottom + px(TypeBottom4K));

    private static double Fraction(BgraImage image, ScreenRect rect, (int R, int G, int B) color)
    {
        var area = rect.Intersect(new ScreenRect(0, 0, image.Width, image.Height));
        if (area.Width <= 0 || area.Height <= 0)
            return 0;
        var hits = 0;
        for (var y = area.Top; y < area.Bottom; y++)
            for (var x = area.Left; x < area.Right; x++)
                if (IsNear(image, x, y, color, ExactTolerance))
                    hits++;
        return hits / (double)(area.Width * area.Height);
    }

    private static bool IsNear(BgraImage image, int x, int y, (int R, int G, int B) color, int tolerance)
    {
        var i = (y * image.Width + x) * 4;
        var p = image.Pixels;
        int db = p[i] - color.B, dg = p[i + 1] - color.G, dr = p[i + 2] - color.R;
        return db * db + dg * dg + dr * dr <= tolerance * tolerance;
    }
}
