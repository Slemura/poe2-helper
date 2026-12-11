using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Formatting;

public static class FarmUi
{
    public static readonly Brush WantFill = Make(0x66, 0xBB, 0x6A, 0x30), AvoidFill = Make(0xEF, 0x53, 0x50, 0x30),
        Off = Make(0xFF, 0xFF, 0xFF, 0x59), Over = Make(0xEF, 0x8A, 0x8A), FilterText = Make(0x90, 0xCA, 0xF9),
        RawText = Make(0xBD, 0xBD, 0xBD), MutedText = Make(0xFF, 0xFF, 0xFF, 0x8C);

    private static readonly Dictionary<string, BitmapImage> Images = [];

    // poe2db icons (Art/2DItems) downscaled to 64 px and embedded in Assets/Farm.
    private static BitmapImage Asset(string name)
    {
        if (Images.TryGetValue(name, out var image))
            return image;
        image = new BitmapImage(new Uri($"pack://application:,,,/Assets/Farm/{name}.png"));
        image.Freeze();
        return Images[name] = image;
    }

    public static ImageSource WaystoneIcon(int tier) => Asset($"waystone-{Math.Clamp(tier, 1, 16)}");

    public static ImageSource TabletIcon(TabletType type) => Asset($"tablet-{type}");

    // Waystones show the top tier of the range; "any" tablet uses the generic Irradiated icon.
    public static ImageSource Icon(FarmPart part) => part.Item == FarmItemKind.Waystone
        ? WaystoneIcon(part.TierMax is > 0 ? part.TierMax : 16)
        : TabletIcon(part.Tablet ?? TabletType.Irradiated);

    public static string TierCaption(FarmPart part) => part.Item != FarmItemKind.Waystone || part.AnyTier
        ? ""
        : part.TierMin == part.TierMax ? $"{part.TierMin}" : $"{Math.Max(1, part.TierMin)}–{(part.TierMax is > 0 ? part.TierMax : 16)}";

    public static string Reward(FarmRewardKind kind) => kind switch
    {
        FarmRewardKind.WaystoneChance => Strings.Farm_Reward_WaystoneChance,
        FarmRewardKind.ItemRarity => Strings.Farm_Reward_ItemRarity,
        FarmRewardKind.PackSize => Strings.Farm_Reward_PackSize,
        FarmRewardKind.MonsterRarity => Strings.Farm_Reward_MonsterRarity,
        FarmRewardKind.MagicMonsters => Strings.Farm_Reward_MagicMonsters,
        FarmRewardKind.RareMonsters => Strings.Farm_Reward_RareMonsters,
        FarmRewardKind.Effectiveness => Strings.Farm_Reward_MonsterEffectiveness,
        _ => "",
    };

    // A reward as the game names the waystone property, in the client's language ("Monster Rarity", "редкость монстров").
    public static string GameReward(FarmRewardKind kind, string language)
    {
        var english = FarmMods.PropertyNames.TryGetValue(kind, out var name) ? name
            : kind == FarmRewardKind.MagicMonsters ? "Magic Monsters"
            : kind == FarmRewardKind.RareMonsters ? "Rare Monsters"
            : null;
        if (english == null)
            return Reward(kind);
        if (language != "ru")
            return english;
        return ClientText.RussianProperties.TryGetValue(english, out var local) ? char.ToLowerInvariant(local[0]) + local[1..] : Reward(kind);
    }

    public static (Brush Fill, Brush Text) RewardColors(FarmRewardKind kind) => kind switch
    {
        FarmRewardKind.WaystoneChance => (Make(0x4D, 0xB6, 0xAC, 0x30), Make(0x80, 0xCB, 0xC4)),
        FarmRewardKind.ItemRarity => (Make(0xFF, 0xD5, 0x4F, 0x2C), Make(0xFF, 0xE0, 0x82)),
        FarmRewardKind.PackSize => (Make(0x81, 0xC7, 0x84, 0x30), Make(0xA5, 0xD6, 0xA7)),
        FarmRewardKind.MonsterRarity => (Make(0xBA, 0x68, 0xC8, 0x30), Make(0xCE, 0x93, 0xD8)),
        FarmRewardKind.Effectiveness => (Make(0xE5, 0x73, 0x73, 0x30), Make(0xEF, 0x9A, 0x9A)),
        FarmRewardKind.MagicMonsters => (Make(0x64, 0xB5, 0xF6, 0x30), Make(0x90, 0xCA, 0xF9)),
        FarmRewardKind.RareMonsters => (Make(0xFF, 0xB7, 0x4D, 0x30), Make(0xFF, 0xCC, 0x80)),
        _ => (Make(0xFF, 0xFF, 0xFF, 0x1C), Make(0xBD, 0xBD, 0xBD)),
    };

    public static IReadOnlyList<FarmBadge> Badges(FarmMod mod, string language)
    {
        var badges = mod.Tiers[^1].Rewards
            .Where(r => r.Kind != FarmRewardKind.Other)
            .Select(r =>
            {
                var (fill, text) = RewardColors(r.Kind);
                return new FarmBadge($"+{r.Value:0.#}% {GameReward(r.Kind, language)}", fill, text);
            }).ToList();
        if (Extra(mod) is { Length: > 0 } extra)
            badges.Add(new FarmBadge(extra, Brushes.Transparent, MutedText));
        return badges;
    }

    public static string Extra(FarmMod mod)
    {
        var parts = new List<string>();
        if (mod.Name != null) parts.Add($"«{mod.Name}»");
        if (mod.Tiers.Count > 1) parts.Add(UiText.Format(Strings.Farm_TierCount, mod.Tiers.Count));
        return string.Join(" · ", parts);
    }

    public static string Detail(FarmMod mod, string language)
    {
        var parts = mod.Tiers[^1].Rewards.Where(r => r.Kind != FarmRewardKind.Other)
            .Select(r => $"+{r.Value:0.#}% {GameReward(r.Kind, language)}").ToList();
        if (Extra(mod) is { Length: > 0 } extra) parts.Add(extra);
        return string.Join(" · ", parts);
    }

    public static string TierTip(FarmMod mod, string language)
    {
        if (mod.Tiers.Count == 1)
            return string.Join("\n", mod.Tiers[0].Lines) + Rewards(mod.Tiers[0]);
        return string.Join("\n\n", mod.Tiers.Select((t, i) => UiText.Format(Strings.Farm_TierLine, i + 1, string.Join(" / ", t.Lines), Rewards(t))));

        string Rewards(FarmModTier tier)
        {
            var list = tier.Rewards.Where(r => r.Kind != FarmRewardKind.Other).Select(r => $"+{r.Value:0.#}% {GameReward(r.Kind, language)}").ToList();
            return list.Count > 0 ? "\n    " + string.Join(" · ", list) : "";
        }
    }

    // The sample is the tier with the most ranges ("1 additional Shrines" vs "(1-2) additional Shrines");
    // bounds come from tiers with the same count.
    public static IReadOnlyList<string> CombinedLines(FarmMod mod)
    {
        if (mod.Tiers.Count == 1)
            return mod.Tiers[0].Lines;
        var sample = mod.Tiers.MaxBy(t => FarmMods.Ranges(t.Lines).Count)!;
        var count = FarmMods.Ranges(sample.Lines).Count;
        if (count == 0)
            return mod.Tiers[^1].Lines;
        var all = mod.Tiers.Select(t => FarmMods.Ranges(t.Lines)).Where(r => r.Count == count).ToList();
        var k = 0;
        return sample.Lines.Select(line => Regex.Replace(line, @"\(-?\d+(?:\.\d+)?[–-]-?\d+(?:\.\d+)?\)", _ =>
        {
            var (a, b) = (all.Min(r => r[k].Min), all.Max(r => r[k].Max));
            k++;
            return $"({a:0.#}–{b:0.#})";
        })).ToList();
    }

    public static List<object> Grouped(IEnumerable<FarmModRow> rows)
    {
        var result = new List<object>();
        foreach (var group in rows.GroupBy(r => (r.Mod.Desecrated, r.Mod.Tablet)).OrderBy(g => g.Key.Desecrated).ThenBy(g => g.Key.Tablet.HasValue).ThenBy(g => g.Key.Tablet))
        {
            if (group.Key.Desecrated)
                result.Add(new FarmGroupHeader(Strings.Farm_Group_Desecrated, null, CraftColors.DesecrationText));
            else if (group.Key.Tablet is { } t)
                result.Add(new FarmGroupHeader(UiText.Format(Strings.Farm_Group_TabletOnly, t), TabletIcon(t), CraftColors.OrbsText));
            else if (result.Count > 0 || rows.Any(r => r.Mod.Desecrated || r.Mod.Tablet != null))
                result.Add(new FarmGroupHeader(rows.First().Mod.Item == FarmItemKind.Tablet ? Strings.Farm_Group_Shared : Strings.Farm_Group_Normal, null, RawText));
            result.AddRange(group);
        }
        return result;
    }

    private static SolidColorBrush Make(byte r, byte g, byte b, byte a = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
