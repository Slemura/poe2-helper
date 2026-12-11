using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Overlays;

// --render-plates: PNG samples of all plates (icons from the cache when already downloaded).
internal static class PlateSamples
{
    public static void Render(string dir)
    {
        Directory.CreateDirectory(dir);
        var icons = AppPaths.Icons;
        ImageSource? Icon(string unit)
        {
            var file = Path.Combine(icons, $"poe2-{unit}.png");
            if (!File.Exists(file))
                return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(file);
            image.EndInit();
            return image;
        }

        MoneyPart Ex(string a) => new(a, "exalted", "ex");
        MoneyPart Div(string a) => new(a, "divine", "div");
        var samples = new (string Name, PriceView View, string Mode)[]
        {
            ("none", new([], Strings.Sample_NotOnNinja, PriceTier.None), ""),
            ("cheap", new([Ex("1.5")], "Orb of Augmentation", PriceTier.Cheap) { LowData = true }, ""),
            ("normal", new([Ex("56")], Strings.Sample_UncutSupport, PriceTier.Normal) { Trend = 88 }, "Ctrl+Alt+C"),
            ("range", new([Ex("3"), Div("2.1")], Strings.Sample_UniqueRange, PriceTier.Normal), ""),
            ("valuable", new([Div("3.88")], "Undying Hate", PriceTier.Valuable) { Trend = -18 }, ""),
            ("stack", new([Div("1.43")], Strings.Sample_Stack, PriceTier.Valuable), "Ctrl+Alt+C"),
            ("valuable-range", new([Div("1.2"), Div("15.98")], Strings.Sample_UncutSkill, PriceTier.Valuable), "Ctrl+Alt+C"),
        };
        var overlay = new PriceOverlay();
        foreach (var (name, view, mode) in samples)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(overlay.Render(view, mode, Icon)));
            using var file = File.Create(Path.Combine(dir, $"plate-{name}.png"));
            encoder.Save(file);
        }

        foreach (var (name, detail) in new[]
        {
            ("note-craft", Strings.Sample_InCraft),
            ("note-loading", Strings.Sample_PricesLoading),
            ("note-levelling", UiText.Format(Strings.Copied_InCraft, "Cannonade Crossbow") + "\n• " +
                UiText.Format(Strings.Levelling_HintBetterNow, "Bleak Crossbow", 62) + "\n• " +
                UiText.Format(Strings.Levelling_HintNext, "Trarthan Cannon", 65, Strings.Levelling_AfterCampaign) + "\n• " +
                UiText.Format(Strings.Levelling_HintUnlock, 63, 4, Strings.Levelling_AfterCampaign) + "\n• " +
                UiText.Format(Strings.Levelling_HintTier, "Adds 11(8-12) to 20(15-22) Physical Damage", 7, 2, 65)),
        })
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(overlay.RenderNote(Strings.Plate_Copied, detail)));
            using var file = File.Create(Path.Combine(dir, $"plate-{name}.png"));
            encoder.Save(file);
        }

        var waystones = new FarmPart { TierMin = 15, TierMax = 16 };
        var breach = new FarmPart { Item = FarmItemKind.Tablet, Tablet = TabletType.Breach };
        FarmItemMod Mod(string text, FarmModMark mark) => new(text, null, mark);
        IReadOnlyList<FarmItemMod> mods =
        [
            Mod("Monsters deal 21% of Damage as Extra Fire", FarmModMark.Neutral),
            Mod("Rare Monsters have 1 additional Modifier", FarmModMark.Want),
            Mod("Area has patches of Chilled Ground", FarmModMark.Neutral),
            Mod("Players have 40% less Recovery Rate of Life and Energy Shield", FarmModMark.Avoid),
        ];
        var good = mods.Select(m => m.Mark == FarmModMark.Avoid ? m with { Mark = FarmModMark.Neutral } : m).ToList();
        var verdicts = new (string Name, FarmVerdict Verdict)[]
        {
            ("farm-ok", new(FarmItemKind.Waystone, "Waystone (Tier 15)", null, 15, false,
                new FarmPartResult(waystones, [], good), [new FarmPartResult(waystones, [], good)], good)),
            ("farm-bad", new(FarmItemKind.Waystone, "Waystone (Tier 15)", null, 15, false,
                new FarmPartResult(waystones, [Strings.Sample_AvoidedMod, "Pack Size 12% < 30%"], mods),
                [new FarmPartResult(waystones, ["…"], mods)], mods)),
            ("farm-none", new(FarmItemKind.Tablet, "Breach Tablet", TabletType.Breach, null, false, null, [],
                [Mod("Breaches in Map have 15% increased Pack Size", FarmModMark.Neutral)])),
            ("farm-tablet", new(FarmItemKind.Tablet, "Breach Tablet", TabletType.Breach, null, false,
                new FarmPartResult(breach, [], [Mod("Breaches in Map have 15% increased Pack Size", FarmModMark.Want)]),
                [new FarmPartResult(breach, [], [])], [Mod("Breaches in Map have 15% increased Pack Size", FarmModMark.Want)])),
        };
        foreach (var (name, verdict) in verdicts)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(overlay.RenderVerdict(verdict, Strings.Sample_TierRarity)));
            using var file = File.Create(Path.Combine(dir, $"plate-{name}.png"));
            encoder.Save(file);
        }

        // Zone layout images are downloaded into the cache when missing.
        var guide = ZoneGuideData.Load();
        var zoneOverlay = new ZoneOverlay();
        foreach (var (code, level) in new[] { ("G1_4", 4), ("G1_13_1", 12), ("G2_2", 19) })
        {
            var zone = guide.Find(code)!;
            var images = zone.Images.Select(i => Task.Run(() => guide.ImageAsync(i, AppPaths.ZoneLayouts)).Result).ToList();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(zoneOverlay.Render(zone, level, images)));
            using var file = File.Create(Path.Combine(dir, $"zone-{code}.png"));
            encoder.Save(file);
        }
        zoneOverlay.Close();

        var notice = new LevellingNotice();
        var noticeEncoder = new PngBitmapEncoder();
        noticeEncoder.Frames.Add(BitmapFrame.Create(notice.Render(16,
            [new("One Hand Swords", "Scimitar", 16), new("Body Armours (Str)", "Chieftain Plate", 15)])));
        using (var file = File.Create(Path.Combine(dir, "levelling-notice.png")))
            noticeEncoder.Save(file);
        notice.Close();
    }
}
