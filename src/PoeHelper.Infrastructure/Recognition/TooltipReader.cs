using System.Diagnostics;
using System.Globalization;
using Windows.Graphics.Imaging;

namespace PoeHelper.Infrastructure.Recognition;

public sealed record TooltipHeader(ScreenRect Header, string Rarity, string[] Lines, bool FromCache);

public sealed class ReadTimings
{
    public double Copy { get; set; }
    public double Lum { get; set; }
    public double Detect { get; set; }
    public double Filter { get; set; }
    public double Ocr { get; set; }
    public double Total { get; set; }
    public int Candidates { get; set; }
    public int Accepted { get; set; }

    public override string ToString()
    {
        var inv = CultureInfo.InvariantCulture;
        return string.Create(inv, $"{Total:0.0} ms (copy {Copy:0.0}, luminance {Lum:0.0}, lines {Detect:0.0}, filter {Filter:0.0}, OCR {Ocr:0.0}; " +
                                  $"candidates {Candidates}->{Accepted})");
    }
}

// Searches around the cursor instead of the whole frame and skips OCR while the same text stays in place.
// Not thread-safe: one instance per caller.
public sealed class TooltipReader(HeaderOcr ocr)
{
    private const double BaseHeight = 2160;
    private const int GemNameMargin4K = 12;

    // Corpus (4K): headers of inventory items are 170-1470 px above the cursor and up to ~1800 px to the side.
    // For ground items the cursor is on the label and the tooltip may be beside or below it, so search the full height.
    public int Above4K { get; init; } = 2160;
    public int Below4K { get; init; } = 2160;
    public int Side4K { get; init; } = 2000;

    private readonly HeaderDetector _detector = new() { Parallel = true };
    private (ScreenRect ScreenRect, ulong MaskHash, TooltipHeader Header)? _last;

    public ScreenRect SearchArea(int frameWidth, int frameHeight, int cursorX, int cursorY)
    {
        var scale = frameHeight / BaseHeight;
        var area = ScreenRect.FromEdges(
            cursorX - (int)(Side4K * scale), cursorY - (int)(Above4K * scale),
            cursorX + (int)(Side4K * scale), cursorY + (int)(Below4K * scale));
        return area.Intersect(new ScreenRect(0, 0, frameWidth, frameHeight));
    }

    public Task<TooltipHeader?> ReadAsync(SoftwareBitmap frame, int cursorX, int cursorY, ReadTimings t)
    {
        var sw = Stopwatch.StartNew();
        var area = SearchArea(frame.PixelWidth, frame.PixelHeight, cursorX, cursorY);
        var image = BgraImage.FromSoftwareBitmap(frame, area);
        t.Copy = sw.Elapsed.TotalMilliseconds;
        return ReadRegionAsync(image, area, frame.PixelHeight / BaseHeight, cursorX, cursorY, t, sw);
    }

    public Task<TooltipHeader?> ReadAsync(BgraImage frame, int cursorX, int cursorY, ReadTimings t)
    {
        var sw = Stopwatch.StartNew();
        var area = SearchArea(frame.Width, frame.Height, cursorX, cursorY);
        var image = frame.Crop(area);
        t.Copy = sw.Elapsed.TotalMilliseconds;
        return ReadRegionAsync(image, area, frame.Height / BaseHeight, cursorX, cursorY, t, sw);
    }

    private async Task<TooltipHeader?> ReadRegionAsync(
        BgraImage image, ScreenRect area, double scale, int cursorX, int cursorY, ReadTimings t, Stopwatch sw)
    {
        var mark = sw.Elapsed.TotalMilliseconds;
        double Lap()
        {
            var now = sw.Elapsed.TotalMilliseconds;
            var d = now - mark;
            mark = now;
            return d;
        }

        if (image.Width == 0 || image.Height == 0)
            return Done(null);

        var localX = cursorX - area.Left;
        var localY = cursorY - area.Top;
        var gem = GemHeaderFinder.Find(image, scale).MinBy(g => g.Header.DistanceTo(localX, localY));
        if (gem != null)
        {
            t.Filter = Lap();
            t.Candidates = t.Accepted = 1;
            var margin = (int)Math.Round(GemNameMargin4K * scale);
            var name = ScreenRect.FromEdges(gem.Name.Left - margin, gem.Name.Top - margin, gem.Name.Right + margin, gem.Name.Bottom + margin);
            return await RecognizeAsync(gem.Header, name, "Gem", singleLine: true,
                scale >= 0.95 ? Preprocess.ColorMask : Preprocess.GrayInverted);
        }

        var lum = image.Luminance(parallel: true);
        t.Lum = Lap();
        var candidates = _detector.Detect(image, lum, scale, allowVirtualTop: area.Top == 0);
        t.Detect = Lap();
        t.Candidates = candidates.Count;

        var accepted = candidates
            .Select(c => (Candidate: c, Area: HeaderOcr.TextArea(c, scale)))
            .Select(c => (c.Candidate, c.Area, Features: HeaderFeatures.Compute(image, lum, c.Area, scale)))
            .Where(c => HeaderFilter.Accept(c.Candidate, c.Features, scale))
            .ToList();
        t.Filter = Lap();
        t.Accepted = accepted.Count;
        if (accepted.Count == 0)
            return Done(null);

        var nearest = HeaderSelection.Nearest(accepted, c => c.Candidate.ScreenRect, localX, localY, scale);
        return await RecognizeAsync(nearest.Candidate.ScreenRect, nearest.Area, HeaderFilter.Classify(nearest.Features).Rarity,
            HeaderFilter.IsSingleLine(nearest.Candidate, scale));

        async Task<TooltipHeader?> RecognizeAsync(ScreenRect localHeader, ScreenRect text, string rarity, bool singleLine,
            Preprocess mode = Preprocess.ColorMask)
        {
            var rect = localHeader.Offset(area.Left, area.Top);
            var crop = HeaderOcr.ToBaseScale(image.Crop(text), scale);
            var mask = HeaderOcr.Prepare(crop, Preprocess.ColorMask);
            var hash = Hash(mask.Pixels);

            // Same banner, same place, same text mask: no OCR needed.
            if (_last is { } last && last.ScreenRect == rect && last.MaskHash == hash)
            {
                t.Ocr = Lap();
                return Done(last.Header with { FromCache = true });
            }

            var lines = await ocr.RecognizeAsync(mode == Preprocess.ColorMask ? mask : HeaderOcr.Prepare(crop, mode), singleLine);
            t.Ocr = Lap();
            var header = new TooltipHeader(rect, rarity, lines, false);
            _last = (rect, hash, header);
            return Done(header);
        }

        TooltipHeader? Done(TooltipHeader? result)
        {
            t.Total = sw.Elapsed.TotalMilliseconds;
            return result;
        }
    }

    // FNV-1a over every 4th pixel of the black-and-white mask.
    private static ulong Hash(byte[] pixels)
    {
        var h = 14695981039346656037UL;
        for (var i = 0; i < pixels.Length; i += 16)
        {
            h ^= pixels[i];
            h *= 1099511628211UL;
        }
        return h;
    }
}
