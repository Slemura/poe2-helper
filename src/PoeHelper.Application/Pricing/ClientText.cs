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
        ("Качество: ", "Quality: "), // unverified
        ("Уровень: ", "Level: "), // gem level, unverified
        ("Гнёзда: ", "Sockets: "), // PoE 1, unverified
        ("Уровень предмета: ", "Item Level: "),
        ("Броня: ", "Armour: "), // unverified
        ("Уклонение: ", "Evasion Rating: "), // unverified
        ("Энергетический щит: ", "Energy Shield: "), // unverified
    ];

    // Item classes with a poe2db mod page. Waystones and tablets stay Russian until the farm check reads Russian mods.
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
        ["Обереги"] = "Charms",
    };

    // { Очернённое Префикс "Каргала" (Уровень: 1) — Камень } -> { Desecrated Prefix Modifier "Каргала" (Tier: 1) — Камень }
    [GeneratedRegex(@"^\{ (?:(?<origin>Ремесленное|Очернённое|Очерненное|Расколотое) )?(?<kind>Префикс|Суффикс)(?<name> ""[^""]+"")?(?: \(Уровень: (?<tier>\d+)\))?(?<rest>(?: — .+?)?) \}$")]
    private static partial Regex RussianModHeader();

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
        for (var i = 0; i < lines.Length; i++)
            lines[i] = Line(lines[i]);
        return string.Join("\n", lines);
    }

    private static string Line(string line)
    {
        var trimmed = line.TrimEnd();
        if (RussianLines.TryGetValue(trimmed, out var english))
            return english;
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
