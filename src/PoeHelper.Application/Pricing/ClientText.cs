using System.Text.RegularExpressions;

namespace PoeHelper.Application.Pricing;

// Item text copied from a non-English client, rewritten with the English labels the parsers read ("Класс предмета: "
// -> "Item Class: ", "Редкость: Уникальный" -> "Rarity: Unique", mod headers). Item names and mod names and lines stay
// as they are: names are translated by LocalNames when pricing, mods by CraftTranslation with poe2db's Russian pages.
// Russian labels are from items copied in the game (2026-12), the trade site's filters and poe2db's page titles (item
// classes); marked "unverified" are not yet seen in a copied item.
public static partial class ClientText
{
    private static readonly (string Local, string English)[] RussianPrefixes =
    [
        ("Класс предмета: ", "Item Class: "),
        ("Редкость: ", "Rarity: "),
        ("Размер стопки: ", "Stack Size: "),
        ("Качество: ", "Quality: "),
        ("Уровень: ", "Level: "), // gem level, unverified
        ("Гнезда: ", "Sockets: "),
        ("Гнёзда: ", "Sockets: "), // PoE 1, unverified
        ("Уровень предмета: ", "Item Level: "),
        ("Броня: ", "Armour: "),
        ("Уклонение: ", "Evasion Rating: "),
        ("Энергетический щит: ", "Energy Shield: "), // unverified
        ("Физический урон: ", "Physical Damage: "), // unverified
        ("Урон от огня: ", "Fire Damage: "), // unverified
        ("Урон от холода: ", "Cold Damage: "), // unverified
        ("Урон от молнии: ", "Lightning Damage: "), // unverified
        ("Урон хаосом: ", "Chaos Damage: "), // unverified
        ("Атак в секунду: ", "Attacks per Second: "), // unverified
        ("Шанс критического удара: ", "Critical Hit Chance: "), // unverified
        // Waystone properties (FarmMods.PropertyNames)
        ("Доступно возрождений: ", "Revives Available: "),
        ("Редкость предметов: ", "Item Rarity: "),
        ("Размер групп монстров: ", "Pack Size: "),
        ("Эффективность монстров: ", "Monster Effectiveness: "),
        ("Шанс выпадения путевого камня: ", "Waystone Drop Chance: "),
        ("Редкость монстров: ", "Monster Rarity: "), // unverified
    ];

    // Waystone properties as the Russian client names them, for farm messages.
    public static readonly IReadOnlyDictionary<string, string> RussianProperties = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Waystone Drop Chance"] = "Шанс выпадения путевого камня",
        ["Item Rarity"] = "Редкость предметов",
        ["Pack Size"] = "Размер групп монстров",
        ["Monster Rarity"] = "Редкость монстров",
        ["Monster Effectiveness"] = "Эффективность монстров",
    };

    // Tablet bases (the trade site's item names): the farm check finds the tablet type by "Breach Tablet" and so on.
    private static readonly (string Local, string English)[] RussianTablets =
    [
        ("Плитка Бездны", "Abyss Tablet"), ("Плитка Разлома", "Breach Tablet"), ("Плитка Делириума", "Delirium Tablet"),
        ("Плитка Экспедиции", "Expedition Tablet"), ("Заражённая плитка", "Irradiated Tablet"), ("Плитка Храма", "Temple Tablet"),
        ("Плитка Смотрителя", "Overseer Tablet"), ("Плитка Ритуала", "Ritual Tablet"),
    ];

    // "Путевой камень (Ур. 15)" -> "Waystone (Tier 15)".
    [GeneratedRegex(@"^Путевой камень \(Ур\. (?<tier>\d+)\)$")]
    private static partial Regex RussianWaystone();

    // Item classes with a poe2db mod page, and waystones and tablets for the farm check.
    private static readonly Dictionary<string, string> RussianClasses = new(StringComparer.Ordinal)
    {
        ["Амулеты"] = "Amulets", ["Кольца"] = "Rings", ["Пояса"] = "Belts",
        ["Нательные доспехи"] = "Body Armours", ["Шлемы"] = "Helmets", ["Перчатки"] = "Gloves", ["Сапоги"] = "Boots",
        ["Щиты"] = "Shields", ["Баклеры"] = "Bucklers", ["Фокусы"] = "Foci", ["Колчаны"] = "Quivers",
        ["Одноручные булавы"] = "One Hand Maces", ["Двуручные булавы"] = "Two Hand Maces", ["Копья"] = "Spears",
        ["Боевые посохи"] = "Quarterstaves", ["Луки"] = "Bows", ["Самострелы"] = "Crossbows", ["Жезлы"] = "Wands",
        ["Посохи"] = "Staves", ["Скипетры"] = "Sceptres", ["Талисманы"] = "Talismans", ["Кистени"] = "Flails",
        ["Когти"] = "Claws", ["Кинжалы"] = "Daggers", ["Одноручные мечи"] = "One Hand Swords",
        ["Двуручные мечи"] = "Two Hand Swords", ["Одноручные топоры"] = "One Hand Axes", ["Двуручные топоры"] = "Two Hand Axes",
        ["Ловушки"] = "Traps", ["Самоцветы"] = "Jewels", ["Флаконы жизни"] = "Life Flasks", ["Флаконы маны"] = "Mana Flasks",
        ["Обереги"] = "Charms", ["Путевые камни"] = "Waystones", ["Плитки"] = "Tablet",
    };

    // { Очернённое Префикс "Каргала" (Уровень: 1) — Камень } -> { Desecrated Prefix Modifier "Каргала" (Tier: 1) — Камень }
    [GeneratedRegex(@"^\{ (?:(?<origin>Ремесленное|Очернённое|Очерненное|Расколотое) )?(?<kind>Префикс|Суффикс)(?<name> ""[^""]+"")?(?: \(Уровень: (?<tier>\d+)\))?(?<rest>(?: — .+?)?) \}$")]
    private static partial Regex RussianModHeader();

    // { Собственное свойство — Здоровье } -> { Implicit Modifier — Здоровье }
    [GeneratedRegex(@"^\{ Собственное свойство(?<rest>(?: — .+?)?) \}$")]
    private static partial Regex RussianImplicitHeader();

    private static readonly Dictionary<string, string> RussianLines = new(StringComparer.Ordinal)
    {
        ["Осквернено"] = "Corrupted",
        ["Неопознано"] = "Unidentified", // unverified
    };

    private static readonly Dictionary<string, string> RussianRarities = new(StringComparer.Ordinal)
    {
        ["Обычный"] = "Normal",
        ["Волшебный"] = "Magic",
        ["Редкий"] = "Rare",
        ["Уникальный"] = "Unique",
        ["Валюта"] = "Currency",
        ["Камень"] = "Gem", // unverified
    };

    public static bool IsRussian(string text) => text.StartsWith(RussianPrefixes[0].Local, StringComparison.Ordinal);

    // English text is returned as is.
    public static string ToEnglishLabels(string text)
    {
        if (!IsRussian(text))
            return text;
        var lines = text.Replace("\r", "").Split('\n');
        var header = true;
        for (var i = 0; i < lines.Length; i++)
        {
            header &= lines[i].TrimEnd() != "--------";
            lines[i] = header ? BaseLine(Line(lines[i])) : Line(lines[i]);
        }
        return string.Join("\n", lines);
    }

    // Waystone and tablet bases in the first block: the farm check reads the tier and the tablet type from them.
    private static string BaseLine(string line)
    {
        if (RussianWaystone().Match(line.TrimEnd()) is { Success: true } m)
            return $"Waystone (Tier {m.Groups["tier"].Value})";
        foreach (var (local, english) in RussianTablets)
            if (line.Contains(local, StringComparison.Ordinal))
                return line.Replace(local, english, StringComparison.Ordinal);
        return line;
    }

    private static string Line(string line)
    {
        var trimmed = line.TrimEnd();
        if (RussianLines.TryGetValue(trimmed, out var english))
            return english;
        if (RussianImplicitHeader().Match(trimmed) is { Success: true } implicitHeader)
            return $"{{ Implicit Modifier{implicitHeader.Groups["rest"].Value} }}";
        if (RussianModHeader().Match(trimmed) is { Success: true } m)
        {
            var origin = m.Groups["origin"].Value switch
            {
                "Ремесленное" => "Crafted ",
                "Расколотое" => "Fractured ",
                "" => "",
                _ => "Desecrated ",
            };
            var kind = m.Groups["kind"].Value == "Префикс" ? "Prefix" : "Suffix";
            var tier = m.Groups["tier"].Success ? $" (Tier: {m.Groups["tier"].Value})" : "";
            return $"{{ {origin}{kind} Modifier{m.Groups["name"].Value}{tier}{m.Groups["rest"].Value} }}";
        }
        foreach (var (local, prefix) in RussianPrefixes)
        {
            if (!trimmed.StartsWith(local, StringComparison.Ordinal))
                continue;
            var value = trimmed[local.Length..];
            if (prefix == "Rarity: " && RussianRarities.TryGetValue(value, out var rarity))
                value = rarity;
            else if (prefix == "Item Class: " && RussianClasses.TryGetValue(value, out var itemClass))
                value = itemClass;
            return prefix + value;
        }
        return line;
    }
}
